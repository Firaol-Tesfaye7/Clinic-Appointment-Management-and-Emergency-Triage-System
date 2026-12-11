using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Hubs;
using ClinicAppointmentSystem.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;

namespace ClinicAppointmentSystem.Handlers;

/// <summary>
/// Audit, notification, and SignalR handlers for the TriageCaseReassignedEvent.
/// Chain: audit → notification (from-doctor + to-doctor + all receptionists) → SignalR.
/// </summary>

public class AuditLogHandler_TriageCaseReassigned
    : IEventHandler<TriageCaseReassignedEvent>
{
    private readonly ApplicationDbContext _db;
    public AuditLogHandler_TriageCaseReassigned(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(TriageCaseReassignedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "TriageCaseReassigned",
            Description =
                $"{e.ReassignedByName} reassigned case {e.CaseNumber} ({e.PatientName}) " +
                $"from {e.FromDoctorName ?? "unassigned"} to {e.ToDoctorName}. " +
                $"Reason: {e.Reason}",
            EntityName  = "TriageCase",
            EntityId    = e.CaseId.ToString(),
            UserId      = e.ReassignedByUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

public class NotificationHandler_TriageCaseReassigned
    : IEventHandler<TriageCaseReassignedEvent>
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public NotificationHandler_TriageCaseReassigned(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager)
    {
        _db          = db;
        _userManager = userManager;
    }

    public async Task HandleAsync(TriageCaseReassignedEvent e, CancellationToken ct = default)
    {
        var url = $"/Triage/Details/{e.CaseId}";

        // Notify the doctor the case was taken FROM (if any and different from reassigner)
        if (!string.IsNullOrEmpty(e.FromDoctorUserId) && e.FromDoctorUserId != e.ReassignedByUserId)
        {
            _db.Notifications.Add(new Notification
            {
                UserId    = e.FromDoctorUserId,
                Title     = "Triage Case Reassigned",
                Message   = $"Case {e.CaseNumber} ({e.PatientName}) has been reassigned " +
                            $"to {e.ToDoctorName}. Reason: {e.Reason}.",
                Type      = NotificationType.Warning,
                ActionUrl = url,
                IsRead    = false,
                CreatedAt = DateTime.UtcNow
            });
        }

        // Notify the doctor the case is being assigned TO
        if (e.ToDoctorUserId != e.ReassignedByUserId)
        {
            _db.Notifications.Add(new Notification
            {
                UserId    = e.ToDoctorUserId,
                Title     = "Triage Case Assigned to You",
                Message   = $"Case {e.CaseNumber} ({e.PatientName}) has been assigned to you " +
                            $"by {e.ReassignedByName}. Reason: {e.Reason}.",
                Type      = NotificationType.Info,
                ActionUrl = url,
                IsRead    = false,
                CreatedAt = DateTime.UtcNow
            });
        }

        // Notify all receptionists
        var receptionists = await _userManager.GetUsersInRoleAsync("Receptionist");
        foreach (var rec in receptionists)
        {
            _db.Notifications.Add(new Notification
            {
                UserId    = rec.Id,
                Title     = "Triage Case Reassigned",
                Message   = $"Case {e.CaseNumber} ({e.PatientName}) reassigned to {e.ToDoctorName}.",
                Type      = NotificationType.Info,
                ActionUrl = url,
                IsRead    = false,
                CreatedAt = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync(ct);
    }
}

public class SignalRHandler_TriageCaseReassigned
    : IEventHandler<TriageCaseReassignedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;

    public SignalRHandler_TriageCaseReassigned(IHubContext<ClinicHub> hub) => _hub = hub;

    public async Task HandleAsync(TriageCaseReassignedEvent e, CancellationToken ct = default)
    {
        // Push queue change to all staff so the queue reflects the reassignment
        await _hub.Clients.Group(ClinicHub.GroupStaff).SendAsync(
            "triageQueueChanged",
            new { caseId = e.CaseId, isCritical = false },
            ct);

        // Live bell push to the new doctor
        await _hub.Clients.Group(ClinicHub.UserGroup(e.ToDoctorUserId)).SendAsync(
            "receiveNotification",
            new
            {
                title   = "Triage Case Assigned to You",
                message = $"Case {e.CaseNumber} ({e.PatientName}) is now your responsibility.",
                type    = 3,   // Danger — triage urgency
                id      = e.CaseId,
                url     = $"/Triage/Details/{e.CaseId}"
            }, ct);
    }
}
