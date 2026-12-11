using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Hubs;
using ClinicAppointmentSystem.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace ClinicAppointmentSystem.Handlers;

// ═══════════════════════════════════════════════════════════════════════════════
// PHASE 8: SCHEDULE APPROVAL EVENT HANDLERS
//
// Each event has: audit → notification → SignalR live push.
// Registration order in EventingExtensions.cs is top-to-bottom.
// ═══════════════════════════════════════════════════════════════════════════════

// ── ScheduleRequestedEvent ──────────────────────────────────────────────────

public class AuditLogHandler_ScheduleRequested
    : IEventHandler<ScheduleRequestedEvent>
{
    private readonly ApplicationDbContext _db;
    public AuditLogHandler_ScheduleRequested(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(ScheduleRequestedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "ScheduleRequested",
            Description = $"{e.RequestedByName} requested a schedule for {e.DoctorName} " +
                         $"on {e.ScheduleDate:dd MMM yyyy}.",
            EntityName  = "DoctorSchedule",
            EntityId    = e.ScheduleId.ToString(),
            UserId      = e.RequestedByUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

public class NotificationHandler_ScheduleRequested
    : IEventHandler<ScheduleRequestedEvent>
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public NotificationHandler_ScheduleRequested(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public async Task HandleAsync(ScheduleRequestedEvent e, CancellationToken ct = default)
    {
        var admins = await _userManager.GetUsersInRoleAsync("Admin");
        foreach (var admin in admins)
        {
            _db.Notifications.Add(new Notification
            {
                UserId    = admin.Id,
                Title     = "Pending Schedule Request",
                Message   = $"{e.RequestedByName} requested a schedule for {e.DoctorName} " +
                           $"on {e.ScheduleDate:dd MMM yyyy}. Review and approve or decline.",
                Type      = NotificationType.Warning,
                ActionUrl = $"/Schedule/Details/{e.ScheduleId}",
                IsRead    = false,
                CreatedAt = DateTime.UtcNow
            });
        }
        await _db.SaveChangesAsync(ct);
    }
}

public class SignalRHandler_ScheduleRequested
    : IEventHandler<ScheduleRequestedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;

    public SignalRHandler_ScheduleRequested(IHubContext<ClinicHub> hub) => _hub = hub;

    public async Task HandleAsync(ScheduleRequestedEvent e, CancellationToken ct = default)
    {
        // Push to all admins so the pending-count badge updates live.
        await _hub.Clients.Group(ClinicHub.GroupAdmins).SendAsync(
            "receiveNotification",
            new
            {
                title   = "Pending Schedule Request",
                message = $"{e.RequestedByName} → {e.DoctorName} on {e.ScheduleDate:dd MMM yyyy}.",
                type    = 2,   // Warning
                id      = e.ScheduleId,
                url     = "/Schedule/Pending"
            }, ct);
    }
}

// ── ScheduleApprovedEvent ───────────────────────────────────────────────────

public class AuditLogHandler_ScheduleApproved
    : IEventHandler<ScheduleApprovedEvent>
{
    private readonly ApplicationDbContext _db;
    public AuditLogHandler_ScheduleApproved(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(ScheduleApprovedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "ScheduleApproved",
            Description = $"{e.ApprovedByName} approved schedule #{e.ScheduleId} for " +
                         $"{e.DoctorName} on {e.ScheduleDate:dd MMM yyyy} " +
                         $"({e.SlotCount} slots generated).",
            EntityName  = "DoctorSchedule",
            EntityId    = e.ScheduleId.ToString(),
            UserId      = e.ApprovedByUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

public class NotificationHandler_ScheduleApproved
    : IEventHandler<ScheduleApprovedEvent>
{
    private readonly ApplicationDbContext _db;
    public NotificationHandler_ScheduleApproved(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(ScheduleApprovedEvent e, CancellationToken ct = default)
    {
        // Notify the requesting doctor/receptionist.
        if (!string.IsNullOrEmpty(e.RequestedByUserId))
        {
            _db.Notifications.Add(new Notification
            {
                UserId    = e.RequestedByUserId,
                Title     = "Schedule Approved",
                Message   = $"Your schedule request for {e.DoctorName} on " +
                           $"{e.ScheduleDate:dd MMM yyyy} has been approved. " +
                           $"{e.SlotCount} time slots are now available for booking.",
                Type      = NotificationType.Success,
                ActionUrl = $"/Schedule/Details/{e.ScheduleId}",
                IsRead    = false,
                CreatedAt = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(ct);
        }
    }
}

public class SignalRHandler_ScheduleApproved
    : IEventHandler<ScheduleApprovedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;

    public SignalRHandler_ScheduleApproved(IHubContext<ClinicHub> hub) => _hub = hub;

    public async Task HandleAsync(ScheduleApprovedEvent e, CancellationToken ct = default)
    {
        if (!string.IsNullOrEmpty(e.RequestedByUserId))
        {
            await _hub.Clients.Group(ClinicHub.UserGroup(e.RequestedByUserId)).SendAsync(
                "receiveNotification",
                new
                {
                    title   = "Schedule Approved",
                    message = $"Your request for {e.ScheduleDate:dd MMM yyyy} was approved.",
                    type    = 1,   // Success
                    id      = e.ScheduleId,
                    url     = "/Schedule/Index"
                }, ct);
        }
    }
}

// ── ScheduleDeclinedEvent ───────────────────────────────────────────────────

public class AuditLogHandler_ScheduleDeclined
    : IEventHandler<ScheduleDeclinedEvent>
{
    private readonly ApplicationDbContext _db;
    public AuditLogHandler_ScheduleDeclined(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(ScheduleDeclinedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "ScheduleDeclined",
            Description = $"{e.DeclinedByName} declined schedule #{e.ScheduleId} for " +
                         $"{e.DoctorName} on {e.ScheduleDate:dd MMM yyyy}. " +
                         $"Reason: {e.DeclineReason}",
            EntityName  = "DoctorSchedule",
            EntityId    = e.ScheduleId.ToString(),
            UserId      = e.DeclinedByUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

public class NotificationHandler_ScheduleDeclined
    : IEventHandler<ScheduleDeclinedEvent>
{
    private readonly ApplicationDbContext _db;
    public NotificationHandler_ScheduleDeclined(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(ScheduleDeclinedEvent e, CancellationToken ct = default)
    {
        if (!string.IsNullOrEmpty(e.RequestedByUserId))
        {
            _db.Notifications.Add(new Notification
            {
                UserId    = e.RequestedByUserId,
                Title     = "Schedule Request Declined",
                Message   = $"Your schedule request for {e.DoctorName} on " +
                           $"{e.ScheduleDate:dd MMM yyyy} was declined. " +
                           $"Reason: {e.DeclineReason}",
                Type      = NotificationType.Warning,
                ActionUrl = null,
                IsRead    = false,
                CreatedAt = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(ct);
        }
    }
}

public class SignalRHandler_ScheduleDeclined
    : IEventHandler<ScheduleDeclinedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;

    public SignalRHandler_ScheduleDeclined(IHubContext<ClinicHub> hub) => _hub = hub;

    public async Task HandleAsync(ScheduleDeclinedEvent e, CancellationToken ct = default)
    {
        if (!string.IsNullOrEmpty(e.RequestedByUserId))
        {
            await _hub.Clients.Group(ClinicHub.UserGroup(e.RequestedByUserId)).SendAsync(
                "receiveNotification",
                new
                {
                    title   = "Schedule Request Declined",
                    message = $"Your request for {e.ScheduleDate:dd MMM yyyy} was declined: {e.DeclineReason}",
                    type    = 2,   // Warning
                    id      = e.ScheduleId,
                    url     = "/Schedule/Index"
                }, ct);
        }
    }
}
