using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClinicAppointmentSystem.Handlers;

// ═══════════════════════════════════════════════════════════════════════════════
// NOTIFICATION HANDLERS
//
// Each handler creates in-app Notification rows.
// Side effects that stay IN the transaction (Phase 2 services handle these):
//   - Slot.Status = Booked / Free
//   - Appointment.Status changes
// Side effects that belong in handlers (here, AFTER the commit):
//   - Notifications — they are informational; losing one is acceptable
//   - AuditLog rows — same reasoning
//   - NeedsAttention flag — informational flag, not a booking lock
//
// The split rule: if it must succeed for the booking to be valid → transaction.
//                 if it's a side effect that informs users → handler.
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Notifies patient and doctor (and optionally receptionist) when a booking is made.
/// </summary>
public class NotificationHandler_AppointmentBooked
    : IEventHandler<AppointmentBookedEvent>
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ILogger<NotificationHandler_AppointmentBooked> _logger;

    public NotificationHandler_AppointmentBooked(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        ILogger<NotificationHandler_AppointmentBooked> logger)
    {
        _db          = db;
        _userManager = userManager;
        _logger      = logger;
    }

    public async Task HandleAsync(AppointmentBookedEvent e, CancellationToken ct = default)
    {
        var dateStr = $"{e.AppointmentDate:dd MMM yyyy} at {e.StartTime:HH:mm}";

        // Patient notification: "Appointment Rescheduled" for reschedules,
        // "Appointment Booked" for new bookings. Never "Confirmed" here —
        // that word is reserved for the AppointmentStatusChanged handler
        // when the doctor actually sets status to Confirmed.
        var patientTitle   = e.IsReschedule ? "Appointment Rescheduled" : "Appointment Booked";
        var patientMessage = e.IsReschedule
            ? $"Your appointment has been rescheduled to {dateStr} " +
              $"with {e.DoctorName} (Ref: {e.AppointmentNumber})."
            : $"Your appointment with {e.DoctorName} on {dateStr} " +
              $"has been booked (Ref: {e.AppointmentNumber}).";

        await AddAsync(e.PatientUserId,
            patientTitle,
            patientMessage,
            NotificationType.Success,
            $"/Patient/Details/{e.AppointmentId}",
            ct);

        // Doctor notification: "Rescheduled Appointment" for reschedules,
        // "New Appointment" for new bookings.
        var doctorTitle   = e.IsReschedule ? "Rescheduled Appointment" : "New Appointment";
        var doctorMessage = e.IsReschedule
            ? $"Rescheduled appointment: {e.PatientName} is now on {dateStr} " +
              $"(Ref: {e.AppointmentNumber}). Service: {e.ServiceName}."
            : $"New appointment: {e.PatientName} on {dateStr} " +
              $"(Ref: {e.AppointmentNumber}). Service: {e.ServiceName}.";

        await AddAsync(e.DoctorUserId,
            doctorTitle,
            doctorMessage,
            NotificationType.Info,
            $"/Doctor/Details/{e.AppointmentId}",
            ct);

        // If a receptionist booked on behalf of the patient, notify them too
        if (e.CreatedByUserId != e.PatientUserId && e.CreatedByUserId != e.DoctorUserId)
        {
            var creator = await _userManager.FindByIdAsync(e.CreatedByUserId);
            if (creator != null && await _userManager.IsInRoleAsync(creator, "Receptionist"))
            {
                await AddAsync(e.CreatedByUserId,
                    "Booking Created",
                    $"Appointment {e.AppointmentNumber} created for {e.PatientName} " +
                    $"with {e.DoctorName} on {dateStr}.",
                    NotificationType.Success,
                    $"/Receptionist/Details/{e.AppointmentId}",
                    ct);
            }
        }

        await _db.SaveChangesAsync(ct);
    }

    // ── Helper shared across this file ───────────────────────────────────────
    private async Task AddAsync(string userId, string title, string message,
        NotificationType type, string? url, CancellationToken ct)
    {
        // Verify user exists before inserting (avoids FK violation)
        var exists = await _db.Users.AnyAsync(u => u.Id == userId, ct);
        if (!exists) return;

        _db.Notifications.Add(new Notification
        {
            UserId    = userId,
            Title     = title,
            Message   = message,
            Type      = type,
            ActionUrl = url,
            IsRead    = false,
            CreatedAt = DateTime.UtcNow
        });
    }
}

/// <summary>
/// Notifies patient, doctor, and all receptionists when an appointment is cancelled.
/// </summary>
public class NotificationHandler_AppointmentCancelled
    : IEventHandler<AppointmentCancelledEvent>
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public NotificationHandler_AppointmentCancelled(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager)
    {
        _db          = db;
        _userManager = userManager;
    }

    public async Task HandleAsync(AppointmentCancelledEvent e, CancellationToken ct = default)
    {
        var dateStr = $"{e.AppointmentDate:dd MMM yyyy} at {e.StartTime:HH:mm}";
        var reasonStr = string.IsNullOrEmpty(e.Reason) ? "" : $" Reason: {e.Reason}";

        // Notify patient (unless they cancelled it themselves)
        if (e.CancelledByUserId != e.PatientUserId)
        {
            AddNotification(e.PatientUserId,
                "Appointment Cancelled",
                $"Your appointment with {e.DoctorName} on {dateStr} " +
                $"(Ref: {e.AppointmentNumber}) has been cancelled.{reasonStr}",
                NotificationType.Warning,
                null);
        }

        // Notify doctor
        if (e.CancelledByUserId != e.DoctorUserId)
        {
            AddNotification(e.DoctorUserId,
                "Appointment Cancelled",
                $"Appointment {e.AppointmentNumber} for {e.PatientName} " +
                $"on {dateStr} has been cancelled.{reasonStr}",
                NotificationType.Warning,
                null);
        }

        // Notify all receptionists
        var receptionists = await _userManager.GetUsersInRoleAsync("Receptionist");
        foreach (var r in receptionists)
        {
            if (r.Id == e.CancelledByUserId) continue;
            AddNotification(r.Id,
                "Appointment Cancelled",
                $"Appointment {e.AppointmentNumber} ({e.PatientName} / {e.DoctorName}) " +
                $"on {dateStr} was cancelled.{reasonStr}",
                NotificationType.Warning,
                null);
        }

        await _db.SaveChangesAsync(ct);
    }

    private void AddNotification(string userId, string title, string message,
        NotificationType type, string? url)
    {
        _db.Notifications.Add(new Notification
        {
            UserId    = userId,
            Title     = title,
            Message   = message,
            Type      = type,
            ActionUrl = url,
            IsRead    = false,
            CreatedAt = DateTime.UtcNow
        });
    }
}

/// <summary>
/// Notifies the patient when a doctor updates their appointment status.
/// </summary>
public class NotificationHandler_AppointmentStatusChanged
    : IEventHandler<AppointmentStatusChangedEvent>
{
    private readonly ApplicationDbContext _db;

    public NotificationHandler_AppointmentStatusChanged(ApplicationDbContext db)
        => _db = db;

    public async Task HandleAsync(AppointmentStatusChangedEvent e, CancellationToken ct = default)
    {
        var dateStr = $"{e.AppointmentDate:dd MMM yyyy} at {e.StartTime:HH:mm}";

        var (title, message, type) = e.NewStatus switch
        {
            Models.AppointmentStatus.Confirmed =>
                ("Appointment Confirmed",
                 $"Your appointment with {e.DoctorName} on {dateStr} " +
                 $"(Ref: {e.AppointmentNumber}) has been confirmed.",
                 NotificationType.Success),

            Models.AppointmentStatus.CheckedIn =>
                ("You Are Checked In",
                 $"You have been checked in for your appointment with {e.DoctorName} " +
                 $"on {dateStr}. The doctor will see you shortly.",
                 NotificationType.Info),

            Models.AppointmentStatus.Completed =>
                ("Appointment Completed",
                 $"Your appointment with {e.DoctorName} on {dateStr} " +
                 $"(Ref: {e.AppointmentNumber}) has been marked as completed.",
                 NotificationType.Success),

            Models.AppointmentStatus.NoShow =>
                ("Appointment Marked No-Show",
                 $"Your appointment with {e.DoctorName} on {dateStr} " +
                 $"(Ref: {e.AppointmentNumber}) has been marked as a no-show.",
                 NotificationType.Warning),

            _ => (null, null, NotificationType.Info)
        };

        if (title == null) return; // no notification for other statuses

        _db.Notifications.Add(new Notification
        {
            UserId    = e.PatientUserId,
            Title     = title,
            Message   = message!,
            Type      = type,
            ActionUrl = $"/Patient/Details/{e.AppointmentId}",
            IsRead    = false,
            CreatedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
    }
}

/// <summary>
/// Notifies each affected patient when a schedule is changed.
/// </summary>
public class NotificationHandler_ScheduleChanged
    : IEventHandler<ScheduleChangedEvent>
{
    private readonly ApplicationDbContext _db;

    public NotificationHandler_ScheduleChanged(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(ScheduleChangedEvent e, CancellationToken ct = default)
    {
        // Load the affected appointments with patient user ids
        var appointments = await _db.Appointments
            .Include(a => a.Patient).ThenInclude(p => p.User)
            .Where(a => e.AffectedAppointmentIds.Contains(a.Id))
            .ToListAsync(ct);

        foreach (var appt in appointments)
        {
            _db.Notifications.Add(new Notification
            {
                UserId    = appt.Patient.UserId,
                Title     = "Schedule Change — Action Required",
                Message   =
                    $"The schedule for {e.DoctorName} on {e.ScheduleDate:dd MMM yyyy} " +
                    $"has changed. Your appointment {appt.AppointmentNumber} may be affected. " +
                    $"Please contact the clinic to confirm. Reason: {e.ChangeReason}",
                Type      = NotificationType.Warning,
                ActionUrl = $"/Patient/Details/{appt.Id}",
                IsRead    = false,
                CreatedAt = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync(ct);
    }
}

/// <summary>
/// Sends a welcome notification to a newly registered patient.
/// </summary>
public class NotificationHandler_UserRegistered
    : IEventHandler<UserRegisteredEvent>
{
    private readonly ApplicationDbContext _db;

    public NotificationHandler_UserRegistered(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(UserRegisteredEvent e, CancellationToken ct = default)
    {
        // Skip the welcome notification for self-registrations that require
        // email confirmation. The welcome is sent later by
        // NotificationHandler_UserEmailConfirmed after the user verifies.
        if (e.RequiresEmailConfirmation) return;

        _db.Notifications.Add(new Notification
        {
            UserId    = e.UserId,
            Title     = "Welcome to FLIY Clinic!",
            Message   =
                $"Hello {e.FullName}, your patient account has been created. " +
                "You can now browse our doctors and book appointments.",
            Type      = NotificationType.Success,
            ActionUrl = "/Patient/Book",
            IsRead    = false,
            CreatedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
    }
}
