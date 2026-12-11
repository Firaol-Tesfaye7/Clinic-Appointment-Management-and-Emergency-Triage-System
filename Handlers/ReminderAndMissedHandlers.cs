using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Hubs;
using ClinicAppointmentSystem.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;

namespace ClinicAppointmentSystem.Handlers;

// ═══════════════════════════════════════════════════════════════════════════════
// PHASE 6 HANDLERS
//
// AppointmentReminderDueEvent  → Audit + Notification + SignalR
// AppointmentMissedEvent       → Audit + Notification (patient + doctor) + SignalR
//
// System actor (UserId = null):
//   The audit page already has a nullable UserId column and displays
//   "System" when UserId is null (see AuditLogController / Views/AuditLog).
//   No seeded system user is needed — null is the correct representation.
// ═══════════════════════════════════════════════════════════════════════════════

// ────────────────────────────────────────────────────────────────────────────
// REMINDER HANDLERS
// ────────────────────────────────────────────────────────────────────────────

/// <summary>Writes an audit row when a reminder is sent.</summary>
public class AuditLogHandler_AppointmentReminderDue
    : IEventHandler<AppointmentReminderDueEvent>
{
    private readonly ApplicationDbContext _db;

    public AuditLogHandler_AppointmentReminderDue(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(AppointmentReminderDueEvent e, CancellationToken ct = default)
    {
        var window = e.ReminderWindowHours == 1 ? "1-hour" : "24-hour";
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "AppointmentReminderSent",
            Description =
                $"{window} reminder sent for appointment {e.AppointmentNumber} " +
                $"({e.PatientName} with {e.DoctorName} on " +
                $"{e.AppointmentDate:dd MMM yyyy} at {e.StartTime:HH:mm}).",
            EntityName  = "Appointment",
            EntityId    = e.AppointmentId.ToString(),
            UserId      = null,    // System actor — background service
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

/// <summary>
/// Creates an in-app notification for the patient (and optionally the doctor)
/// when a reminder is due.
/// </summary>
public class NotificationHandler_AppointmentReminderDue
    : IEventHandler<AppointmentReminderDueEvent>
{
    private readonly ApplicationDbContext _db;

    public NotificationHandler_AppointmentReminderDue(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(AppointmentReminderDueEvent e, CancellationToken ct = default)
    {
        var dateStr = $"{e.AppointmentDate:dd MMM yyyy} at {e.StartTime:HH:mm}";
        var window  = e.ReminderWindowHours == 1 ? "in about 1 hour" : "tomorrow";

        // Patient reminder
        _db.Notifications.Add(new Notification
        {
            UserId    = e.PatientUserId,
            Title     = "Appointment Reminder",
            Message   =
                $"Reminder: your appointment with {e.DoctorName} " +
                $"({e.ServiceName}) is {window} — {dateStr}. " +
                $"Reference: {e.AppointmentNumber}.",
            Type      = NotificationType.Info,
            ActionUrl = $"/Patient/Details/{e.AppointmentId}",
            IsRead    = false,
            CreatedAt = DateTime.UtcNow
        });

        // Doctor reminder (only for the 1-hour window — actionable at that point)
        if (e.ReminderWindowHours == 1)
        {
            _db.Notifications.Add(new Notification
            {
                UserId    = e.DoctorUserId,
                Title     = "Upcoming Patient",
                Message   =
                    $"{e.PatientName} has an appointment with you in about 1 hour " +
                    $"({dateStr}). Ref: {e.AppointmentNumber}.",
                Type      = NotificationType.Info,
                ActionUrl = $"/Doctor/Details/{e.AppointmentId}",
                IsRead    = false,
                CreatedAt = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync(ct);
    }
}

/// <summary>
/// Pushes a live receiveNotification to the patient's per-user SignalR group
/// when a reminder fires.
/// </summary>
public class SignalRHandler_AppointmentReminderDue
    : IEventHandler<AppointmentReminderDueEvent>
{
    private readonly IHubContext<ClinicHub> _hub;

    public SignalRHandler_AppointmentReminderDue(IHubContext<ClinicHub> hub) => _hub = hub;

    public async Task HandleAsync(AppointmentReminderDueEvent e, CancellationToken ct = default)
    {
        var dateStr = $"{e.AppointmentDate:dd MMM yyyy} at {e.StartTime:HH:mm}";
        var window  = e.ReminderWindowHours == 1 ? "in about 1 hour" : "tomorrow";

        // Patient live push
        await _hub.Clients.Group(ClinicHub.UserGroup(e.PatientUserId)).SendAsync(
            "receiveNotification",
            new
            {
                title   = "Appointment Reminder",
                message = $"Your appointment with {e.DoctorName} is {window} ({dateStr}).",
                type    = 0,    // Info
                id      = e.AppointmentId,
                url     = $"/Patient/Details/{e.AppointmentId}"
            }, ct);

        // Doctor live push for 1-hour window
        if (e.ReminderWindowHours == 1)
        {
            await _hub.Clients.Group(ClinicHub.UserGroup(e.DoctorUserId)).SendAsync(
                "receiveNotification",
                new
                {
                    title   = "Upcoming Patient",
                    message = $"{e.PatientName} — appointment in ~1 hour ({dateStr}).",
                    type    = 0,
                    id      = e.AppointmentId,
                    url     = $"/Doctor/Details/{e.AppointmentId}"
                }, ct);
        }
    }
}

// ────────────────────────────────────────────────────────────────────────────
// MISSED (NO-SHOW) HANDLERS
// ────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Writes an audit row when the background service marks an appointment NoShow.
/// Actor is null (System) — the audit page shows "System" for null UserId.
/// </summary>
public class AuditLogHandler_AppointmentMissed
    : IEventHandler<AppointmentMissedEvent>
{
    private readonly ApplicationDbContext _db;

    public AuditLogHandler_AppointmentMissed(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(AppointmentMissedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "AppointmentNoShow",
            Description =
                $"Appointment {e.AppointmentNumber} ({e.PatientName} with {e.DoctorName} " +
                $"on {e.AppointmentDate:dd MMM yyyy} at {e.StartTime:HH:mm}–{e.EndTime:HH:mm}) " +
                $"was automatically marked NoShow by the background service " +
                $"(grace period elapsed).",
            EntityName  = "Appointment",
            EntityId    = e.AppointmentId.ToString(),
            UserId      = null,   // System actor
            NewValues   = "{\"Status\":\"NoShow\",\"Actor\":\"System\"}",
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

/// <summary>
/// Notifies the patient and doctor when an appointment is automatically marked NoShow.
/// </summary>
public class NotificationHandler_AppointmentMissed
    : IEventHandler<AppointmentMissedEvent>
{
    private readonly ApplicationDbContext _db;

    public NotificationHandler_AppointmentMissed(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(AppointmentMissedEvent e, CancellationToken ct = default)
    {
        var dateStr = $"{e.AppointmentDate:dd MMM yyyy} at {e.StartTime:HH:mm}";

        _db.Notifications.Add(new Notification
        {
            UserId    = e.PatientUserId,
            Title     = "Appointment Marked No-Show",
            Message   =
                $"Your appointment with {e.DoctorName} on {dateStr} " +
                $"(Ref: {e.AppointmentNumber}) was automatically marked no-show " +
                $"because no check-in was recorded.",
            Type      = NotificationType.Warning,
            ActionUrl = $"/Patient/Details/{e.AppointmentId}",
            IsRead    = false,
            CreatedAt = DateTime.UtcNow
        });

        _db.Notifications.Add(new Notification
        {
            UserId    = e.DoctorUserId,
            Title     = "Patient No-Show",
            Message   =
                $"Patient {e.PatientName} did not attend their appointment " +
                $"on {dateStr} (Ref: {e.AppointmentNumber}). " +
                $"It has been automatically marked no-show.",
            Type      = NotificationType.Warning,
            ActionUrl = $"/Doctor/Details/{e.AppointmentId}",
            IsRead    = false,
            CreatedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
    }
}

/// <summary>
/// Pushes live updates when an appointment is auto-marked NoShow:
///   - receiveNotification to the patient's per-user group
///   - receiveNotification to the doctor's per-user group
///   - appointmentScheduleChanged to Receptionists so the daily schedule refreshes
/// </summary>
public class SignalRHandler_AppointmentMissed
    : IEventHandler<AppointmentMissedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;
    private readonly ILogger<SignalRHandler_AppointmentMissed> _logger;

    public SignalRHandler_AppointmentMissed(
        IHubContext<ClinicHub> hub,
        ILogger<SignalRHandler_AppointmentMissed> logger)
    {
        _hub    = hub;
        _logger = logger;
    }

    public async Task HandleAsync(AppointmentMissedEvent e, CancellationToken ct = default)
    {
        var dateStr = $"{e.AppointmentDate:dd MMM yyyy} at {e.StartTime:HH:mm}";

        // Patient: live bell notification
        await _hub.Clients.Group(ClinicHub.UserGroup(e.PatientUserId)).SendAsync(
            "receiveNotification",
            new
            {
                title   = "Appointment Marked No-Show",
                message = $"Your appointment with {e.DoctorName} on {dateStr} was marked no-show.",
                type    = 2,    // Warning
                id      = e.AppointmentId,
                url     = $"/Patient/Details/{e.AppointmentId}"
            }, ct);

        // Doctor: live bell notification
        await _hub.Clients.Group(ClinicHub.UserGroup(e.DoctorUserId)).SendAsync(
            "receiveNotification",
            new
            {
                title   = "Patient No-Show",
                message = $"{e.PatientName} did not attend ({dateStr}).",
                type    = 2,
                id      = e.AppointmentId,
                url     = $"/Doctor/Details/{e.AppointmentId}"
            }, ct);

        // Receptionists: trigger daily schedule refresh
        await _hub.Clients.Group(ClinicHub.GroupReceptionists).SendAsync(
            "appointmentScheduleChanged",
            new
            {
                appointmentId     = e.AppointmentId,
                appointmentNumber = e.AppointmentNumber,
                doctorUserId      = e.DoctorUserId,
                newStatus         = "NoShow",
                date              = e.AppointmentDate.ToString("yyyy-MM-dd")
            }, ct);

        _logger.LogInformation(
            "[SignalR] AppointmentMissed signals sent for appointment {Id} ({Ref}).",
            e.AppointmentId, e.AppointmentNumber);
    }
}
