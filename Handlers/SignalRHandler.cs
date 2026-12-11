using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Hubs;
using ClinicAppointmentSystem.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClinicAppointmentSystem.Handlers;

// ═══════════════════════════════════════════════════════════════════════════════
// SIGNALR HANDLERS
//
// These run AFTER the audit and notification handlers in the handler chain.
// They push real-time messages to connected clients through ClinicHub.
//
// A SignalR failure NEVER breaks a booking or triage submission because:
//   1. DispatchAsync is called only AFTER SaveChangesAsync succeeded.
//   2. Each handler runs in its own try/catch inside EventDispatcher.
//   3. If IHubContext.Clients.Group(...).SendAsync throws, the exception is
//      caught by the dispatcher — other handlers and the booking result are
//      completely unaffected.
//
// PAYLOAD SECURITY:
//   - Queue-changed signals carry NO patient data (just a signal string + caseId).
//   - Appointment signals carry only appointment-level identifiers.
//   - Per-user notifications carry only that user's own notification data.
//   - Triage queue content is re-fetched server-side by the queue page.
// ═══════════════════════════════════════════════════════════════════════════════

// ── Triage: push "queue changed" to staff on any triage event ─────────────────

/// <summary>
/// Pushes a "triageQueueChanged" signal to all staff (Doctors, Receptionists,
/// Admins) when a new triage case is submitted. Staff queue pages re-fetch.
/// </summary>
public class SignalRHandler_TriageCaseSubmitted
    : IEventHandler<TriageCaseSubmittedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;
    private readonly ILogger<SignalRHandler_TriageCaseSubmitted> _logger;

    public SignalRHandler_TriageCaseSubmitted(
        IHubContext<ClinicHub> hub,
        ILogger<SignalRHandler_TriageCaseSubmitted> logger)
    {
        _hub    = hub;
        _logger = logger;
    }

    public async Task HandleAsync(TriageCaseSubmittedEvent e, CancellationToken ct = default)
    {
        // Signal: "triageQueueChanged" — no patient data, just a trigger
        // isCritical flag lets the JS highlight the row in red
        await _hub.Clients.Group(ClinicHub.GroupStaff).SendAsync(
            "triageQueueChanged",
            new { caseId = e.CaseId, isCritical = e.IsCritical },
            ct);

        _logger.LogInformation(
            "[SignalR] triageQueueChanged sent to Staff for case {CaseId}.", e.CaseId);
    }
}

/// <summary>Pushes queue-changed to staff when triage priority changes.</summary>
public class SignalRHandler_TriagePriorityChanged
    : IEventHandler<TriagePriorityChangedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;

    public SignalRHandler_TriagePriorityChanged(IHubContext<ClinicHub> hub) => _hub = hub;

    public async Task HandleAsync(TriagePriorityChangedEvent e, CancellationToken ct = default)
    {
        await _hub.Clients.Group(ClinicHub.GroupStaff).SendAsync(
            "triageQueueChanged",
            new { caseId = e.CaseId, isCritical = e.NewPriority == Models.TriagePriority.Critical },
            ct);
    }
}

/// <summary>Pushes queue-changed to staff when triage case status changes.</summary>
public class SignalRHandler_TriageCaseStatusChanged
    : IEventHandler<TriageCaseStatusChangedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;

    public SignalRHandler_TriageCaseStatusChanged(IHubContext<ClinicHub> hub) => _hub = hub;

    public async Task HandleAsync(TriageCaseStatusChangedEvent e, CancellationToken ct = default)
    {
        await _hub.Clients.Group(ClinicHub.GroupStaff).SendAsync(
            "triageQueueChanged",
            new { caseId = e.CaseId, isCritical = false },
            ct);
    }
}

// ── Appointments: push "scheduleChanged" to Receptionists ────────────────────

/// <summary>
/// Notifies receptionists and doctors live when an appointment is booked,
/// so the daily schedule updates without a page reload.
/// Also pushes "slotTaken" to the per-doctor booking group so only booking
/// pages viewing THIS doctor see the slot go grey without a refresh.
/// </summary>
public class SignalRHandler_AppointmentBooked
    : IEventHandler<AppointmentBookedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;

    public SignalRHandler_AppointmentBooked(IHubContext<ClinicHub> hub) => _hub = hub;

    public async Task HandleAsync(AppointmentBookedEvent e, CancellationToken ct = default)
    {
        // Notify receptionists: daily schedule needs refreshing
        await _hub.Clients.Group(ClinicHub.GroupReceptionists).SendAsync(
            "appointmentScheduleChanged",
            new
            {
                appointmentId     = e.AppointmentId,
                appointmentNumber = e.AppointmentNumber,
                doctorUserId      = e.DoctorUserId,
                date              = e.AppointmentDate.ToString("yyyy-MM-dd")
            }, ct);

        // Notify booking pages viewing THIS doctor that the time is now taken.
        // Pushed to the per-doctor group (booking-doctor-{DoctorProfileId}) so
        // only the relevant booking pages receive it — not every connected client.
        // "scheduleDate" (yyyy-MM-dd) is included so the booking-page JS can ignore
        // pushes that do not match the date it is currently showing.
        await _hub.Clients.Group(ClinicHub.BookingGroup(e.DoctorProfileId)).SendAsync(
            "slotTaken",
            new
            {
                scheduleDate = e.AppointmentDate.ToString("yyyy-MM-dd"),
                startTime    = e.StartTime.ToString("HH:mm"),
                endTime      = e.EndTime.ToString("HH:mm")
            },
            ct);
    }
}

/// <summary>Notifies receptionists live when an appointment is cancelled.</summary>
public class SignalRHandler_AppointmentCancelled
    : IEventHandler<AppointmentCancelledEvent>
{
    private readonly IHubContext<ClinicHub> _hub;

    public SignalRHandler_AppointmentCancelled(IHubContext<ClinicHub> hub) => _hub = hub;

    public async Task HandleAsync(AppointmentCancelledEvent e, CancellationToken ct = default)
    {
        await _hub.Clients.Group(ClinicHub.GroupReceptionists).SendAsync(
            "appointmentScheduleChanged",
            new
            {
                appointmentId     = e.AppointmentId,
                appointmentNumber = e.AppointmentNumber,
                doctorUserId      = e.DoctorUserId,
                date              = e.AppointmentDate.ToString("yyyy-MM-dd")
            }, ct);

        // Push slotFreed to booking pages viewing THIS doctor so they can
        // re-enable this time. Carries start/end time so the booking-page JS can
        // rebuild the option label ("HH:mm – HH:mm") and re-insert it in the
        // correct time order without an extra server round-trip.
        // "scheduleDate" (yyyy-MM-dd) lets the booking-page JS ignore the push
        // when the page is showing a different date.
        await _hub.Clients.Group(ClinicHub.BookingGroup(e.DoctorProfileId)).SendAsync(
            "slotFreed",
            new
            {
                scheduleDate = e.AppointmentDate.ToString("yyyy-MM-dd"),
                startTime    = e.StartTime.ToString("HH:mm"),
                endTime      = e.EndTime.ToString("HH:mm")
            },
            ct);
    }
}

/// <summary>Notifies receptionists live when appointment status changes (e.g. check-in).</summary>
public class SignalRHandler_AppointmentStatusChanged
    : IEventHandler<AppointmentStatusChangedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;

    public SignalRHandler_AppointmentStatusChanged(IHubContext<ClinicHub> hub) => _hub = hub;

    public async Task HandleAsync(AppointmentStatusChangedEvent e, CancellationToken ct = default)
    {
        await _hub.Clients.Group(ClinicHub.GroupReceptionists).SendAsync(
            "appointmentScheduleChanged",
            new
            {
                appointmentId     = e.AppointmentId,
                appointmentNumber = e.AppointmentNumber,
                newStatus         = e.NewStatus.ToString(),
                date              = e.AppointmentDate.ToString("yyyy-MM-dd")
            }, ct);

        // Push receiveNotification to the patient so their bell updates live
        // Payload: title, message, type, id only — no other patients' data
        var (title, msg, type) = e.NewStatus switch
        {
            Models.AppointmentStatus.Confirmed =>
                ("Appointment Confirmed", $"Your appointment (Ref: {e.AppointmentNumber}) has been confirmed.", 1),
            Models.AppointmentStatus.CheckedIn =>
                ("You Are Checked In", $"You have been checked in (Ref: {e.AppointmentNumber}).", 0),
            Models.AppointmentStatus.Completed =>
                ("Appointment Completed", $"Your appointment (Ref: {e.AppointmentNumber}) is complete.", 1),
            Models.AppointmentStatus.NoShow =>
                ("Appointment Marked No-Show", $"Your appointment (Ref: {e.AppointmentNumber}) was marked no-show.", 2),
            _ => (null, null, 0)
        };

        if (title != null)
        {
            await _hub.Clients.Group(ClinicHub.UserGroup(e.PatientUserId)).SendAsync(
                "receiveNotification",
                new { title, message = msg, type, id = e.AppointmentId, url = $"/Patient/Details/{e.AppointmentId}" },
                ct);
        }
    }
}

// ── Per-user notification push for triage events ─────────────────────────────
// These push receiveNotification to each affected user's per-user group,
// so the bell count and toast update live for every notification row created.

/// <summary>
/// Pushes receiveNotification to all doctors and receptionists when a triage
/// case is submitted. Registered patients linked to the case also get a notification.
/// Critical cases use type=3 (Danger) for the red banner.
/// </summary>
public class SignalRHandler_TriageNotifications
    : IEventHandler<TriageCaseSubmittedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;
    private readonly UserManager<ApplicationUser> _userManager;

    public SignalRHandler_TriageNotifications(
        IHubContext<ClinicHub> hub,
        UserManager<ApplicationUser> userManager)
    {
        _hub = hub;
        _userManager = userManager;
    }

    public async Task HandleAsync(TriageCaseSubmittedEvent e, CancellationToken ct = default)
    {
        var notifType = e.IsCritical ? 3 : 2; // Danger for Critical, Warning otherwise
        var title = e.IsCritical ? "CRITICAL: New Triage Case" : "New Triage Case";
        var message = $"Case {e.CaseNumber}: {e.PatientName} - {e.ChiefComplaint}. Priority: {e.AssignedPriority}.";
        var url = $"/Triage/Details/{e.CaseId}";

        // Push to all doctors and receptionists individually (per-user groups)
        var doctors = await _userManager.GetUsersInRoleAsync("Doctor");
        foreach (var doc in doctors)
        {
            await _hub.Clients.Group(ClinicHub.UserGroup(doc.Id)).SendAsync(
                "receiveNotification", new { title, message, type = notifType, id = e.CaseId, url }, ct);
        }

        var receptionists = await _userManager.GetUsersInRoleAsync("Receptionist");
        foreach (var rec in receptionists)
        {
            await _hub.Clients.Group(ClinicHub.UserGroup(rec.Id)).SendAsync(
                "receiveNotification", new { title, message, type = notifType, id = e.CaseId, url }, ct);
        }
    }
}

/// <summary>
/// Pushes receiveNotification to affected patients on ScheduleChanged.
/// Also pushes to the staff member who made the change.
/// </summary>
public class SignalRHandler_ScheduleNotifications
    : IEventHandler<ScheduleChangedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;
    private readonly ApplicationDbContext _db;

    public SignalRHandler_ScheduleNotifications(
        IHubContext<ClinicHub> hub,
        ApplicationDbContext db)
    {
        _hub = hub;
        _db = db;
    }

    public async Task HandleAsync(ScheduleChangedEvent e, CancellationToken ct = default)
    {
        // Load affected patients to push to their per-user groups
        var patients = await _db.Appointments
            .Include(a => a.Patient).ThenInclude(p => p.User)
            .Where(a => e.AffectedAppointmentIds.Contains(a.Id))
            .Select(a => a.Patient.User.Id)
            .ToListAsync(ct);

        var title = "Schedule Change — Action Required";
        var message = $"The schedule for {e.DoctorName} on {e.ScheduleDate:dd MMM yyyy} has changed.";

        foreach (var userId in patients)
        {
            await _hub.Clients.Group(ClinicHub.UserGroup(userId)).SendAsync(
                "receiveNotification", new { title, message, type = 2, id = e.ScheduleId, url = "/Patient/MyAppointments" }, ct);
        }
    }
}

/// <summary>
/// Pushes receiveNotification to the newly registered user (welcome).
/// </summary>
public class SignalRHandler_UserRegistered
    : IEventHandler<UserRegisteredEvent>
{
    private readonly IHubContext<ClinicHub> _hub;

    public SignalRHandler_UserRegistered(IHubContext<ClinicHub> hub) => _hub = hub;

    public async Task HandleAsync(UserRegisteredEvent e, CancellationToken ct = default)
    {
        await _hub.Clients.Group(ClinicHub.UserGroup(e.UserId)).SendAsync(
            "receiveNotification",
            new
            {
                title = "Welcome to FLIY Clinic!",
                message = $"Hello {e.FullName}, your patient account has been created.",
                type = 1, // Success
                id = 0,
                url = "/Patient/Book"
            }, ct);
    }
}
