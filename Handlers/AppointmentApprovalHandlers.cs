using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Hubs;
using ClinicAppointmentSystem.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;

namespace ClinicAppointmentSystem.Handlers;

// ═══════════════════════════════════════════════════════════════════════════════
// APPOINTMENT APPROVAL & PAYMENT HANDLERS
// Each handler follows the existing pattern: audit → notification → SignalR.
// ═══════════════════════════════════════════════════════════════════════════════

// ── AppointmentApproved ──────────────────────────────────────────────────────

public class AuditLogHandler_AppointmentApproved : IEventHandler<AppointmentApprovedEvent>
{
    private readonly ApplicationDbContext _db;
    public AuditLogHandler_AppointmentApproved(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(AppointmentApprovedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "AppointmentApproved",
            Description = $"{e.ApprovedByName} approved appointment {e.AppointmentNumber} for " +
                          $"{e.PatientName} with {e.DoctorName} on {e.AppointmentDate:dd MMM yyyy}." +
                          (e.ConsultationFee.HasValue ? $" Fee: ETB {e.ConsultationFee:N2}." : ""),
            EntityName  = "Appointment",
            EntityId    = e.AppointmentId.ToString(),
            UserId      = e.ApprovedByUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

public class NotificationHandler_AppointmentApproved : IEventHandler<AppointmentApprovedEvent>
{
    private readonly ApplicationDbContext _db;
    public NotificationHandler_AppointmentApproved(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(AppointmentApprovedEvent e, CancellationToken ct = default)
    {
        // Notify patient
        _db.Notifications.Add(new Notification
        {
            UserId    = e.PatientUserId,
            Title     = "Appointment Approved",
            Message   = $"Your appointment with {e.DoctorName} on {e.AppointmentDate:dd MMM yyyy} " +
                        $"at {e.StartTime:HH:mm} (Ref: {e.AppointmentNumber}) has been approved." +
                        (e.ConsultationFee.HasValue ? $" Consultation fee: ETB {e.ConsultationFee:N2}." : ""),
            Type      = NotificationType.Success,
            ActionUrl = $"/Patient/Details/{e.AppointmentId}",
            IsRead    = false,
            CreatedAt = DateTime.UtcNow
        });

        // Notify doctor
        _db.Notifications.Add(new Notification
        {
            UserId    = e.DoctorUserId,
            Title     = "New Confirmed Appointment",
            Message   = $"Appointment {e.AppointmentNumber}: {e.PatientName} on " +
                        $"{e.AppointmentDate:dd MMM yyyy} at {e.StartTime:HH:mm}.",
            Type      = NotificationType.Info,
            ActionUrl = $"/Doctor/Details/{e.AppointmentId}",
            IsRead    = false,
            CreatedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
    }
}

public class SignalRHandler_AppointmentApproved : IEventHandler<AppointmentApprovedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;

    public SignalRHandler_AppointmentApproved(IHubContext<ClinicHub> hub) => _hub = hub;

    public async Task HandleAsync(AppointmentApprovedEvent e, CancellationToken ct = default)
    {
        // Push to patient
        await _hub.Clients.Group(ClinicHub.UserGroup(e.PatientUserId)).SendAsync(
            "receiveNotification",
            new { title = "Appointment Approved", message = $"Your appointment {e.AppointmentNumber} has been approved.", type = 1, id = e.AppointmentId, url = $"/Patient/Details/{e.AppointmentId}" },
            ct);

        // Push to doctor (new confirmed appointment in their list)
        await _hub.Clients.Group(ClinicHub.UserGroup(e.DoctorUserId)).SendAsync(
            "receiveNotification",
            new { title = "New Confirmed Appointment", message = $"{e.PatientName} — {e.AppointmentDate:dd MMM} at {e.StartTime:HH:mm}.", type = 0, id = e.AppointmentId, url = $"/Doctor/Details/{e.AppointmentId}" },
            ct);

        // Push schedule changed to receptionists
        await _hub.Clients.Group(ClinicHub.GroupReceptionists).SendAsync(
            "appointmentScheduleChanged",
            new { appointmentId = e.AppointmentId, appointmentNumber = e.AppointmentNumber, date = e.AppointmentDate.ToString("yyyy-MM-dd"), newStatus = "Confirmed" },
            ct);
    }
}

// ── AppointmentRejected ──────────────────────────────────────────────────────

public class AuditLogHandler_AppointmentRejected : IEventHandler<AppointmentRejectedEvent>
{
    private readonly ApplicationDbContext _db;
    public AuditLogHandler_AppointmentRejected(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(AppointmentRejectedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "AppointmentRejected",
            Description = $"{e.RejectedByName} rejected appointment {e.AppointmentNumber} for " +
                          $"{e.PatientName} with {e.DoctorName}. Reason: {e.Reason}",
            EntityName  = "Appointment",
            EntityId    = e.AppointmentId.ToString(),
            UserId      = e.RejectedByUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

public class NotificationHandler_AppointmentRejected : IEventHandler<AppointmentRejectedEvent>
{
    private readonly ApplicationDbContext _db;
    public NotificationHandler_AppointmentRejected(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(AppointmentRejectedEvent e, CancellationToken ct = default)
    {
        _db.Notifications.Add(new Notification
        {
            UserId    = e.PatientUserId,
            Title     = "Appointment Request Declined",
            Message   = $"Your appointment request with {e.DoctorName} on " +
                        $"{e.AppointmentDate:dd MMM yyyy} at {e.StartTime:HH:mm} " +
                        $"(Ref: {e.AppointmentNumber}) was declined. Reason: {e.Reason}. " +
                        "You may submit a new request.",
            Type      = NotificationType.Warning,
            ActionUrl = "/Patient/Book",
            IsRead    = false,
            CreatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);
    }
}

public class SignalRHandler_AppointmentRejected : IEventHandler<AppointmentRejectedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;
    public SignalRHandler_AppointmentRejected(IHubContext<ClinicHub> hub) => _hub = hub;

    public async Task HandleAsync(AppointmentRejectedEvent e, CancellationToken ct = default)
    {
        await _hub.Clients.Group(ClinicHub.UserGroup(e.PatientUserId)).SendAsync(
            "receiveNotification",
            new { title = "Appointment Declined", message = $"Your appointment request {e.AppointmentNumber} was declined. Reason: {e.Reason}", type = 2, id = e.AppointmentId, url = "/Patient/Book" },
            ct);
    }
}

// ── AppointmentPaymentRecorded ────────────────────────────────────────────────

public class AuditLogHandler_AppointmentPaymentRecorded : IEventHandler<AppointmentPaymentRecordedEvent>
{
    private readonly ApplicationDbContext _db;
    public AuditLogHandler_AppointmentPaymentRecorded(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(AppointmentPaymentRecordedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "PaymentRecorded",
            Description = $"Payment of ETB {e.AmountPaid:N2} recorded for appointment " +
                          $"{e.AppointmentNumber} ({e.PatientName}).",
            EntityName  = "AppointmentPayment",
            EntityId    = e.AppointmentId.ToString(),
            UserId      = e.RecordedByUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}
