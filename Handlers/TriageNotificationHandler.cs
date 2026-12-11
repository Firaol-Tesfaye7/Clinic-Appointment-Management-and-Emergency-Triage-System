using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ClinicAppointmentSystem.Handlers;

/// <summary>
/// Notification handlers for triage events.
/// TriageCaseSubmitted: notify all doctors and receptionists (urgent for Critical).
/// TriagePriorityChanged: notify all doctors and receptionists.
/// TriageCaseStatusChanged: notify assigned doctor and receptionists where relevant.
/// </summary>

public class NotificationHandler_TriageCaseSubmitted
    : IEventHandler<TriageCaseSubmittedEvent>
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public NotificationHandler_TriageCaseSubmitted(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager)
    {
        _db          = db;
        _userManager = userManager;
    }

    public async Task HandleAsync(TriageCaseSubmittedEvent e, CancellationToken ct = default)
    {
        // Critical cases use Danger type (red); others use Warning (yellow).
        var notifType = e.IsCritical
            ? NotificationType.Danger
            : NotificationType.Warning;

        var title = e.IsCritical
            ? "CRITICAL: New Triage Case"
            : "New Triage Case";

        var message = $"Case {e.CaseNumber}: {e.PatientName} - {e.ChiefComplaint}. " +
                      $"Priority: {e.AssignedPriority}. Submitted by {e.SubmittedByName}.";

        var url = $"/Triage/Details/{e.CaseId}";

        // Notify all doctors
        var doctors = await _userManager.GetUsersInRoleAsync("Doctor");
        foreach (var doc in doctors)
            AddNotification(doc.Id, title, message, notifType, url);

        // Notify all receptionists
        var receptionists = await _userManager.GetUsersInRoleAsync("Receptionist");
        foreach (var rec in receptionists)
            AddNotification(rec.Id, title, message, notifType, url);

        // If the patient is registered, notify them too (simpler wording)
        var triageCase = await _db.TriageCases
            .Include(t => t.Patient).ThenInclude(p => p.User)
            .FirstOrDefaultAsync(t => t.Id == e.CaseId, ct);

        if (triageCase?.Patient?.User != null)
        {
            AddNotification(triageCase.Patient.User.Id,
                "Triage Case Submitted",
                $"Your triage case {e.CaseNumber} has been submitted. " +
                $"Priority: {e.AssignedPriority}. Please wait for the doctor.",
                NotificationType.Info,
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

public class NotificationHandler_TriagePriorityChanged
    : IEventHandler<TriagePriorityChangedEvent>
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public NotificationHandler_TriagePriorityChanged(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager)
    {
        _db          = db;
        _userManager = userManager;
    }

    public async Task HandleAsync(TriagePriorityChangedEvent e, CancellationToken ct = default)
    {
        var message = $"Case {e.CaseNumber} ({e.PatientName}) priority changed " +
                      $"from {e.OldPriority} to {e.NewPriority}. Reason: {e.Reason}.";

        var notifType = e.NewPriority == TriagePriority.Critical
            ? NotificationType.Danger
            : NotificationType.Warning;

        // Notify all doctors
        var doctors = await _userManager.GetUsersInRoleAsync("Doctor");
        foreach (var doc in doctors)
            AddNotification(doc.Id, "Triage Priority Changed", message, notifType,
                $"/Triage/Details/{e.CaseId}");

        // Notify all receptionists
        var receptionists = await _userManager.GetUsersInRoleAsync("Receptionist");
        foreach (var rec in receptionists)
            AddNotification(rec.Id, "Triage Priority Changed", message, notifType,
                $"/Triage/Details/{e.CaseId}");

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

public class NotificationHandler_TriageCaseStatusChanged
    : IEventHandler<TriageCaseStatusChangedEvent>
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public NotificationHandler_TriageCaseStatusChanged(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager)
    {
        _db          = db;
        _userManager = userManager;
    }

    public async Task HandleAsync(TriageCaseStatusChangedEvent e, CancellationToken ct = default)
    {
        // Notify receptionists about status changes
        var receptionists = await _userManager.GetUsersInRoleAsync("Receptionist");

        var (title, message) = e.NewStatus switch
        {
            TriageCaseStatus.InTreatment =>
                ("Case Taken",
                 $"Case {e.CaseNumber} ({e.PatientName}) is now in treatment" +
                 (e.DoctorName != null ? $" with {e.DoctorName}." : ".")),

            TriageCaseStatus.Completed =>
                ("Case Completed",
                 $"Case {e.CaseNumber} ({e.PatientName}) has been completed."),

            TriageCaseStatus.LeftWithoutBeingSeen =>
                ("Patient Left",
                 $"Patient {e.PatientName} (case {e.CaseNumber}) left without being seen."),

            _ => (null, (string?)null)
        };

        if (title == null) return;

        foreach (var rec in receptionists)
            AddNotification(rec.Id, title, message!,
                NotificationType.Info, $"/Triage/Details/{e.CaseId}");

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
