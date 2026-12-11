using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Models;

namespace ClinicAppointmentSystem.Hubs;

/// <summary>
/// ClinicHub — the single SignalR hub for the application.
///
/// SECURITY:
///   [Authorize] rejects unauthenticated connections at the hub level.
///   Cookie authentication is used (set up in Program.cs with AddSignalR).
///   Group membership is assigned on connect by ROLE — patients never join
///   staff groups. All group pushes happen from server-side handlers only.
///   No client-callable methods that change data.
///
/// GROUPS (used for targeted pushes):
///   "Doctors"       — all users in the Doctor role
///   "Receptionists" — all users in the Receptionist role
///   "Admins"        — all users in the Admin role
///   "Staff"         — Doctors + Receptionists + Admins (for queue updates)
///   "user-{id}"     — one group per user for private notifications
///   "booking-doctor-{DoctorProfileId}" — per-doctor group joined on demand by
///     a booking page (via JoinBookingGroup) so it receives slotTaken/slotFreed
///     for that doctor only. Patients never join staff groups, only this one.
///
/// PAYLOAD SECURITY:
///   Patient connections receive ONLY their own user-group notifications.
///   Patients are never added to Doctors / Receptionists / Admins / Staff groups.
///   Triage queue data (vitals, symptoms, other patients' names) is NEVER
///   sent to a patient connection.
/// </summary>
[Authorize]
public class ClinicHub : Hub
{
    // Group name constants — used by hub AND by SignalR handlers so spellings match
    public const string GroupDoctors        = "Doctors";
    public const string GroupReceptionists  = "Receptionists";
    public const string GroupAdmins         = "Admins";
    public const string GroupTriageNurses   = "TriageNurses";
    public const string GroupStaff          = "Staff";   // Doctors + Receptionists + Admins (NOT nurses)

    /// <summary>
    /// Per-doctor booking group. A booking page that is viewing Doctor X joins
    /// "booking-doctor-{X}" so it receives "slotTaken"/"slotFreed" pushes for
    /// THAT doctor only — instead of broadcasting every slot change to every
    /// connected client (the old Clients.All behaviour).
    /// </summary>
    public const string BookingGroupPrefix = "booking-doctor-";

    /// <summary>Per-user group name — used for private notification pushes.</summary>
    public static string UserGroup(string userId) => $"user-{userId}";

    /// <summary>Per-doctor booking group name (keyed by DoctorProfile.Id).</summary>
    public static string BookingGroup(int doctorProfileId) => $"{BookingGroupPrefix}{doctorProfileId}";

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ApplicationDbContext _db;
    private readonly ILogger<ClinicHub> _logger;

    public ClinicHub(
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext db,
        ILogger<ClinicHub> logger)
    {
        _userManager = userManager;
        _db          = db;
        _logger      = logger;
    }

    public override async Task OnConnectedAsync()
    {
        var user = await _userManager.GetUserAsync(Context.User!);
        if (user == null) return;

        var roles = await _userManager.GetRolesAsync(user);
        var groupsJoined = new List<string> { UserGroup(user.Id) };

        // Always add to the per-user group (private notifications)
        await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(user.Id));

        // Add to role-based groups — patients are NOT added to any staff group
        if (await _userManager.IsInRoleAsync(user, "Doctor"))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, GroupDoctors);
            await Groups.AddToGroupAsync(Context.ConnectionId, GroupStaff);
            groupsJoined.Add(GroupDoctors);
            groupsJoined.Add(GroupStaff);
        }
        else if (await _userManager.IsInRoleAsync(user, "Receptionist"))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, GroupReceptionists);
            await Groups.AddToGroupAsync(Context.ConnectionId, GroupStaff);
            groupsJoined.Add(GroupReceptionists);
            groupsJoined.Add(GroupStaff);
        }
        else if (await _userManager.IsInRoleAsync(user, "Admin"))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, GroupAdmins);
            await Groups.AddToGroupAsync(Context.ConnectionId, GroupStaff);
            groupsJoined.Add(GroupAdmins);
            groupsJoined.Add(GroupStaff);
        }
        else if (await _userManager.IsInRoleAsync(user, "TriageNurse"))
        {
            // Nurses are deliberately NOT in the Staff group: it carries queue-wide signals about cases
            // that are not theirs. Their assignment alerts arrive on their private per-user group.
            await Groups.AddToGroupAsync(Context.ConnectionId, GroupTriageNurses);
            groupsJoined.Add(GroupTriageNurses);
        }
        // Patients: only in their per-user group — no staff groups

        _logger.LogInformation(
            "[ClinicHub] User {UserId} ({Email}) connected. Roles: [{Roles}]. Groups joined: [{Groups}]",
            user.Id, user.Email, string.Join(", ", roles), string.Join(", ", groupsJoined));

        await base.OnConnectedAsync();
    }

    // ── Client-callable methods ───────────────────────────────────────────────
    //
    // These are the ONLY client → server calls in this hub. They change NO data:
    // they only add/remove the caller's connection from a SignalR group so the
    // booking page receives "slotTaken"/"slotFreed" for the doctor it is viewing.
    //
    // Security:
    //   - The hub is [Authorize], so only authenticated users can call them.
    //   - JoinBookingGroup validates that the DoctorProfileId exists in the
    //     database before adding the connection to any group — a client cannot
    //     join a group for a non-existent doctor.
    //   - Each connection is limited to ONE booking group at a time. Joining a
    //     new one automatically leaves the previous one (enforced server-side via
    //     the Context.Items dictionary).
    //   - Group membership is connection-scoped and expires when the connection
    //     closes — it grants no data access, only message routing.

    // Per-connection item key that tracks the currently joined booking group id.
    private const string BookingGroupItemKey = "currentBookingGroupId";

    /// <summary>
    /// Adds the calling connection to the per-doctor booking group so it receives
    /// live "slotTaken"/"slotFreed" pushes for that doctor.
    /// Validates the doctor exists. Enforces one booking group per connection:
    /// automatically leaves the previous group before joining the new one.
    /// Called by the booking page when a doctor is selected. No data changes.
    /// </summary>
    public async Task JoinBookingGroup(int doctorProfileId)
    {
        var user = await _userManager.GetUserAsync(Context.User!);
        if (user == null) return;

        // Validate: reject calls for non-existent doctor profiles.
        // This prevents a client from joining arbitrarily-named groups.
        var doctorExists = await _db.DoctorProfiles
            .AnyAsync(d => d.Id == doctorProfileId && d.IsActive);
        if (!doctorExists)
        {
            _logger.LogWarning(
                "[ClinicHub] Connection {ConnId} (user {Email}) tried to join booking group " +
                "for unknown or inactive DoctorProfileId={DoctorProfileId}. Rejected.",
                Context.ConnectionId, user.Email, doctorProfileId);
            return;
        }

        // Enforce one booking group per connection: leave the previous one first.
        if (Context.Items.TryGetValue(BookingGroupItemKey, out var prev) &&
            prev is int prevId && prevId != doctorProfileId)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, BookingGroup(prevId));
            _logger.LogDebug(
                "[ClinicHub] Connection {ConnId} auto-left booking group '{OldGroup}' " +
                "before joining '{NewGroup}'.",
                Context.ConnectionId, BookingGroup(prevId), BookingGroup(doctorProfileId));
        }

        Context.Items[BookingGroupItemKey] = doctorProfileId;
        await Groups.AddToGroupAsync(Context.ConnectionId, BookingGroup(doctorProfileId));
        _logger.LogInformation(
            "[ClinicHub] Connection {ConnId} (user {Email}) joined booking group '{Group}'.",
            Context.ConnectionId, user.Email, BookingGroup(doctorProfileId));
    }

    /// <summary>
    /// Removes the calling connection from a doctor's booking group.
    /// Called by the booking page when the user picks a different doctor.
    /// JoinBookingGroup already handles the leave-then-join sequence, so this
    /// is only needed if the page wants to leave without immediately joining another.
    /// </summary>
    public async Task LeaveBookingGroup(int doctorProfileId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, BookingGroup(doctorProfileId));
        if (Context.Items.TryGetValue(BookingGroupItemKey, out var cur) &&
            cur is int curId && curId == doctorProfileId)
        {
            Context.Items.Remove(BookingGroupItemKey);
        }
        _logger.LogDebug(
            "[ClinicHub] Connection {ConnId} left booking group '{Group}'.",
            Context.ConnectionId, BookingGroup(doctorProfileId));
    }
}
