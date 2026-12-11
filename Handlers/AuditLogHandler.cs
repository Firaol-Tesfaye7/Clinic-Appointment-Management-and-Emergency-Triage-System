using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Models;
using Microsoft.Extensions.Logging;

namespace ClinicAppointmentSystem.Handlers;

// ═══════════════════════════════════════════════════════════════════════════════
// AUDIT LOG HANDLER
//
// Writes one immutable AuditLog row per event.
// One class per event type keeps each handler small and easy to read/test.
// If the DB write fails the exception bubbles to EventDispatcher which logs it
// and continues — the booking is NOT affected.
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>Writes an audit row when an appointment is booked.</summary>
public class AuditLogHandler_AppointmentBooked
    : IEventHandler<AppointmentBookedEvent>
{
    private readonly ApplicationDbContext _db;
    private readonly ILogger<AuditLogHandler_AppointmentBooked> _logger;

    public AuditLogHandler_AppointmentBooked(
        ApplicationDbContext db,
        ILogger<AuditLogHandler_AppointmentBooked> logger)
    {
        _db     = db;
        _logger = logger;
    }

    public async Task HandleAsync(AppointmentBookedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "AppointmentBooked",
            Description =
                $"{e.PatientName} booked appointment {e.AppointmentNumber} " +
                $"with {e.DoctorName} on {e.AppointmentDate:dd MMM yyyy} at {e.StartTime:HH:mm}. " +
                $"Service: {e.ServiceName}.",
            EntityName  = "Appointment",
            EntityId    = e.AppointmentId.ToString(),
            UserId      = e.CreatedByUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

/// <summary>Writes an audit row when an appointment is cancelled.</summary>
public class AuditLogHandler_AppointmentCancelled
    : IEventHandler<AppointmentCancelledEvent>
{
    private readonly ApplicationDbContext _db;

    public AuditLogHandler_AppointmentCancelled(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(AppointmentCancelledEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "AppointmentCancelled",
            Description =
                $"Appointment {e.AppointmentNumber} for {e.PatientName} " +
                $"on {e.AppointmentDate:dd MMM yyyy} at {e.StartTime:HH:mm} was cancelled. " +
                $"Reason: {e.Reason ?? "none provided"}.",
            EntityName  = "Appointment",
            EntityId    = e.AppointmentId.ToString(),
            UserId      = e.CancelledByUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

/// <summary>Writes an audit row when appointment status changes.</summary>
public class AuditLogHandler_AppointmentStatusChanged
    : IEventHandler<AppointmentStatusChangedEvent>
{
    private readonly ApplicationDbContext _db;

    public AuditLogHandler_AppointmentStatusChanged(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(AppointmentStatusChangedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "AppointmentStatusChanged",
            Description =
                $"Appointment {e.AppointmentNumber} status changed " +
                $"from {e.OldStatus} to {e.NewStatus} " +
                $"for patient {e.PatientName} with {e.DoctorName}.",
            EntityName  = "Appointment",
            EntityId    = e.AppointmentId.ToString(),
            UserId      = e.ChangedByUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

/// <summary>Writes an audit row when a schedule changes while appointments exist.</summary>
public class AuditLogHandler_ScheduleChanged
    : IEventHandler<ScheduleChangedEvent>
{
    private readonly ApplicationDbContext _db;

    public AuditLogHandler_ScheduleChanged(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(ScheduleChangedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "ScheduleChanged",
            Description =
                $"{e.DoctorName}'s schedule on {e.ScheduleDate:dd MMM yyyy} was changed. " +
                $"Reason: {e.ChangeReason}. " +
                $"Affected appointments: {e.AffectedAppointmentIds.Count}.",
            EntityName  = "DoctorSchedule",
            EntityId    = e.ScheduleId.ToString(),
            UserId      = e.ChangedByUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

/// <summary>Writes an audit row when a new patient registers.</summary>
public class AuditLogHandler_UserRegistered
    : IEventHandler<UserRegisteredEvent>
{
    private readonly ApplicationDbContext _db;

    public AuditLogHandler_UserRegistered(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(UserRegisteredEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "UserRegistered",
            Description = $"New patient registered: {e.FullName} ({e.Email}).",
            EntityName  = "ApplicationUser",
            EntityId    = e.UserId,
            // Use the receptionist as the actor when set; otherwise the patient
            // registered themselves (UserId is both actor and entity).
            UserId      = e.RegisteredByUserId ?? e.UserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}
