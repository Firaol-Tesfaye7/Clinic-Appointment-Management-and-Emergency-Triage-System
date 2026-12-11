using ClinicAppointmentSystem.Services;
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
// TRIAGE NURSE WORKFLOW HANDLERS
//
// Audit → Notification → SignalR for each event, matching the existing pattern.
// Payloads carry minimal patient data — no clinical details in notifications.
// ═══════════════════════════════════════════════════════════════════════════════

// ── NurseAssigned ───────────────────────────────────────────────────────────

public class AuditLogHandler_NurseAssigned : IEventHandler<NurseAssignedEvent>
{
    private readonly ApplicationDbContext _db;
    public AuditLogHandler_NurseAssigned(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(NurseAssignedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "NurseAssigned",
            Description = $"{e.AssignedByName} assigned case {e.CaseNumber} ({e.PatientName}) to nurse {e.NurseName}.",
            EntityName  = "TriageCase",
            EntityId    = e.CaseId.ToString(),
            UserId      = e.AssignedByUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

public class NotificationHandler_NurseAssigned : IEventHandler<NurseAssignedEvent>
{
    private readonly ApplicationDbContext _db;
    public NotificationHandler_NurseAssigned(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(NurseAssignedEvent e, CancellationToken ct = default)
    {
        var assignmentTime = ClinicTime.Format(e.OccurredAtUtc);

        // Notify the assigned nurse — prominent Danger (red) notification
        _db.Notifications.Add(new Notification
        {
            UserId    = e.NurseUserId,
            Title     = "NEW PATIENT ASSIGNMENT",
            Message   = $"Case {e.CaseNumber} ({e.PatientName}) assigned at {assignmentTime}. Please accept and begin triage.",
            Type      = NotificationType.Danger,
            ActionUrl = $"/TriageNurse/Assessment/{e.CaseId}",
            IsRead    = false,
            CreatedAt = DateTime.UtcNow
        });

        // Confirm to the receptionist who assigned
        _db.Notifications.Add(new Notification
        {
            UserId    = e.AssignedByUserId,
            Title     = "Nurse Assignment Confirmed",
            Message   = $"Case {e.CaseNumber} ({e.PatientName}) has been assigned to {e.NurseName}.",
            Type      = NotificationType.Success,
            ActionUrl = $"/Receptionist/NurseAssignment",
            IsRead    = false,
            CreatedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
    }
}

public class SignalRHandler_NurseAssigned : IEventHandler<NurseAssignedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;
    private readonly ILogger<SignalRHandler_NurseAssigned> _logger;

    public SignalRHandler_NurseAssigned(IHubContext<ClinicHub> hub, ILogger<SignalRHandler_NurseAssigned> logger)
    {
        _hub = hub;
        _logger = logger;
    }

    public async Task HandleAsync(NurseAssignedEvent e, CancellationToken ct = default)
    {
        // Push a prominent RED assignment notification to the assigned nurse's per-user group.
        // type=3 (Danger) triggers the red banner/toast in the layout JS.
        // Includes case number and assignment time — no clinical details.
        var assignmentTime = ClinicTime.Format(e.OccurredAtUtc);
        await _hub.Clients.Group(ClinicHub.UserGroup(e.NurseUserId)).SendAsync(
            "nurseAssignmentReceived",
            new
            {
                title       = "NEW PATIENT ASSIGNMENT",
                message     = $"Case {e.CaseNumber} ({e.PatientName}) assigned at {assignmentTime}. Please accept and begin triage.",
                type        = 3, // Danger — red indicator
                id          = e.CaseId,
                caseNumber  = e.CaseNumber,
                patientName = e.PatientName,
                assignedAt  = assignmentTime,
                isNew       = true
            }, ct);

        // Also push via receiveNotification so the bell badge updates
        await _hub.Clients.Group(ClinicHub.UserGroup(e.NurseUserId)).SendAsync(
            "receiveNotification",
            new
            {
                title   = "NEW PATIENT ASSIGNMENT",
                message = $"Case {e.CaseNumber} ({e.PatientName}) assigned at {assignmentTime}.",
                type    = 3, // Danger — red
                id      = e.CaseId,
                url     = $"/TriageNurse/Assessment/{e.CaseId}"
            }, ct);

        // Push queue-changed to receptionists so the awaiting-nurse list updates
        await _hub.Clients.Group(ClinicHub.GroupReceptionists).SendAsync(
            "nurseQueueChanged",
            new { caseId = e.CaseId },
            ct);

        // Push nurse-availability-changed to receptionists so the nurse panel updates
        await _hub.Clients.Group(ClinicHub.GroupReceptionists).SendAsync(
            "nurseAvailabilityChanged",
            new { nurseProfileId = e.NurseProfileId },
            ct);

        _logger.LogInformation("[SignalR] NurseAssigned: red notification sent to nurse {NurseName} for case {CaseId}.", e.NurseName, e.CaseId);
    }
}

// ── NurseAccepted ───────────────────────────────────────────────────────────

public class AuditLogHandler_NurseAccepted : IEventHandler<NurseAcceptedEvent>
{
    private readonly ApplicationDbContext _db;
    public AuditLogHandler_NurseAccepted(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(NurseAcceptedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "NurseAcceptedAssignment",
            Description = $"Nurse {e.NurseName} accepted case {e.CaseNumber} ({e.PatientName}).",
            EntityName  = "TriageCase",
            EntityId    = e.CaseId.ToString(),
            UserId      = e.NurseUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

public class NotificationHandler_NurseAccepted : IEventHandler<NurseAcceptedEvent>
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public NotificationHandler_NurseAccepted(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public async Task HandleAsync(NurseAcceptedEvent e, CancellationToken ct = default)
    {
        // Notify all receptionists that the nurse accepted
        var receptionists = await _userManager.GetUsersInRoleAsync("Receptionist");
        foreach (var rec in receptionists)
        {
            _db.Notifications.Add(new Notification
            {
                UserId    = rec.Id,
                Title     = "Nurse Accepted Assignment",
                Message   = $"Nurse {e.NurseName} accepted case {e.CaseNumber} ({e.PatientName}). Triage in progress.",
                Type      = NotificationType.Info,
                ActionUrl = $"/Triage/Details/{e.CaseId}",
                IsRead    = false,
                CreatedAt = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync(ct);
    }
}

public class SignalRHandler_NurseAccepted : IEventHandler<NurseAcceptedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;

    public SignalRHandler_NurseAccepted(IHubContext<ClinicHub> hub) => _hub = hub;

    public async Task HandleAsync(NurseAcceptedEvent e, CancellationToken ct = default)
    {
        // Push to receptionists: nurse accepted, queue changed
        await _hub.Clients.Group(ClinicHub.GroupReceptionists).SendAsync(
            "nurseQueueChanged", new { caseId = e.CaseId }, ct);

        // Push to staff: triage queue changed
        await _hub.Clients.Group(ClinicHub.GroupStaff).SendAsync(
            "triageQueueChanged", new { caseId = e.CaseId, isCritical = false }, ct);

        // Push nurse availability update to receptionists
        await _hub.Clients.Group(ClinicHub.GroupReceptionists).SendAsync(
            "nurseAvailabilityChanged", new { nurseProfileId = e.NurseProfileId }, ct);
    }
}

// ── NurseAvailabilityChanged ─────────────────────────────────────────────────

public class AuditLogHandler_NurseAvailabilityChanged : IEventHandler<NurseAvailabilityChangedEvent>
{
    private readonly ApplicationDbContext _db;
    public AuditLogHandler_NurseAvailabilityChanged(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(NurseAvailabilityChangedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "NurseAvailabilityChanged",
            Description = $"Nurse {e.NurseName} changed availability from {e.OldStatus} to {e.NewStatus}.",
            EntityName  = "NurseProfile",
            EntityId    = e.NurseProfileId.ToString(),
            UserId      = e.ChangedByUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

public class SignalRHandler_NurseAvailabilityChanged : IEventHandler<NurseAvailabilityChangedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;

    public SignalRHandler_NurseAvailabilityChanged(IHubContext<ClinicHub> hub) => _hub = hub;

    public async Task HandleAsync(NurseAvailabilityChangedEvent e, CancellationToken ct = default)
    {
        // Push to all receptionists so the assignment panel updates in real time
        await _hub.Clients.Group(ClinicHub.GroupReceptionists).SendAsync(
            "nurseAvailabilityChanged",
            new
            {
                nurseProfileId = e.NurseProfileId,
                nurseName      = e.NurseName,
                newStatus      = (int)e.NewStatus,
                newStatusName  = e.NewStatus.ToString()
            }, ct);

        // Also push to admins
        await _hub.Clients.Group(ClinicHub.GroupAdmins).SendAsync(
            "nurseAvailabilityChanged",
            new
            {
                nurseProfileId = e.NurseProfileId,
                nurseName      = e.NurseName,
                newStatus      = (int)e.NewStatus,
                newStatusName  = e.NewStatus.ToString()
            }, ct);
    }
}

// ── NurseAssessmentCompleted ─────────────────────────────────────────────────

public class AuditLogHandler_NurseAssessmentCompleted : IEventHandler<NurseAssessmentCompletedEvent>
{
    private readonly ApplicationDbContext _db;
    public AuditLogHandler_NurseAssessmentCompleted(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(NurseAssessmentCompletedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "NurseAssessmentCompleted",
            Description = $"Nurse {e.NurseName} completed triage assessment for case {e.CaseNumber} ({e.PatientName}). Priority: {e.AssignedPriority}. Case moved to doctor queue.",
            EntityName  = "TriageCase",
            EntityId    = e.CaseId.ToString(),
            UserId      = e.NurseUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

public class NotificationHandler_NurseAssessmentCompleted : IEventHandler<NurseAssessmentCompletedEvent>
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public NotificationHandler_NurseAssessmentCompleted(
        ApplicationDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public async Task HandleAsync(NurseAssessmentCompletedEvent e, CancellationToken ct = default)
    {
        var notifType = e.IsCritical ? NotificationType.Danger : NotificationType.Info;
        var title = e.IsCritical
            ? "CRITICAL: Triage Assessment Complete — Doctor Needed"
            : "Triage Assessment Complete";
        var message = $"Case {e.CaseNumber} ({e.PatientName}) has completed triage by {e.NurseName}. " +
                       $"Priority: {e.AssignedPriority}. Please review and accept.";
        var url = $"/Triage/Details/{e.CaseId}";

        // Notify all doctors
        var doctors = await _userManager.GetUsersInRoleAsync("Doctor");
        foreach (var doc in doctors)
        {
            _db.Notifications.Add(new Notification
            {
                UserId    = doc.Id,
                Title     = title,
                Message   = message,
                Type      = notifType,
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
                Title     = "Triage Assessment Complete",
                Message   = $"Case {e.CaseNumber} ({e.PatientName}) assessed by {e.NurseName}. Now in the doctor queue.",
                Type      = NotificationType.Info,
                ActionUrl = url,
                IsRead    = false,
                CreatedAt = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync(ct);
    }
}

public class SignalRHandler_NurseAssessmentCompleted : IEventHandler<NurseAssessmentCompletedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ILogger<SignalRHandler_NurseAssessmentCompleted> _logger;

    public SignalRHandler_NurseAssessmentCompleted(
        IHubContext<ClinicHub> hub,
        UserManager<ApplicationUser> userManager,
        ILogger<SignalRHandler_NurseAssessmentCompleted> logger)
    {
        _hub = hub;
        _userManager = userManager;
        _logger = logger;
    }

    public async Task HandleAsync(NurseAssessmentCompletedEvent e, CancellationToken ct = default)
    {
        // Push triageQueueChanged to all staff so the doctor queue refreshes
        await _hub.Clients.Group(ClinicHub.GroupStaff).SendAsync(
            "triageQueueChanged",
            new { caseId = e.CaseId, isCritical = e.IsCritical },
            ct);

        // Push per-user notification to all doctors
        var notifType = e.IsCritical ? 3 : 0; // Danger for Critical, Info otherwise
        var title = e.IsCritical
            ? "CRITICAL: Triage Complete — Doctor Needed"
            : "Triage Assessment Complete";
        var message = $"Case {e.CaseNumber} ({e.PatientName}) — Priority {e.AssignedPriority}.";

        var doctors = await _userManager.GetUsersInRoleAsync("Doctor");
        foreach (var doc in doctors)
        {
            await _hub.Clients.Group(ClinicHub.UserGroup(doc.Id)).SendAsync(
                "receiveNotification",
                new { title, message, type = notifType, id = e.CaseId, url = $"/Triage/Details/{e.CaseId}" }, ct);
        }

        _logger.LogInformation("[SignalR] NurseAssessmentCompleted: case {CaseId} entered doctor queue.", e.CaseId);
    }
}

// ── NurseAssignmentReassigned ─────────────────────────────────────────────────

public class AuditLogHandler_NurseAssignmentReassigned : IEventHandler<NurseAssignmentReassignedEvent>
{
    private readonly ApplicationDbContext _db;
    public AuditLogHandler_NurseAssignmentReassigned(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(NurseAssignmentReassignedEvent e, CancellationToken ct = default)
    {
        var toNurse = e.ToNurseName ?? "unassigned pool";
        var fromNurse = e.FromNurseName ?? "unassigned pool";
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "NurseAssignmentReassigned",
            Description = $"{e.ReassignedByName} reassigned case {e.CaseNumber} ({e.PatientName}) " +
                          $"from nurse {fromNurse} to {toNurse}. Reason: {e.Reason}",
            EntityName  = "TriageCase",
            EntityId    = e.CaseId.ToString(),
            UserId      = e.ReassignedByUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

public class SignalRHandler_NurseAssignmentReassigned : IEventHandler<NurseAssignmentReassignedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;
    private readonly ApplicationDbContext _db;

    public SignalRHandler_NurseAssignmentReassigned(IHubContext<ClinicHub> hub, ApplicationDbContext db)
    {
        _hub = hub;
        _db  = db;
    }

    public async Task HandleAsync(NurseAssignmentReassignedEvent e, CancellationToken ct = default)
    {
        // Push to receptionists: nurse queue changed
        await _hub.Clients.Group(ClinicHub.GroupReceptionists).SendAsync(
            "nurseQueueChanged", new { caseId = e.CaseId }, ct);

        // The nurse the case was taken FROM gets a personal push (in addition to
        // the Notification row written by NotificationHandler_NurseAssignmentReassigned).
        if (e.FromNurseProfileId.HasValue)
        {
            var fromNurseUserId = await _db.NurseProfiles
                .Where(n => n.Id == e.FromNurseProfileId.Value)
                .Select(n => n.UserId)
                .FirstOrDefaultAsync(ct);
            if (!string.IsNullOrEmpty(fromNurseUserId))
            {
                await _hub.Clients.Group(ClinicHub.UserGroup(fromNurseUserId)).SendAsync(
                    "receiveNotification",
                    new
                    {
                        title   = "Case Reassigned Away From You",
                        message = $"Case {e.CaseNumber} was reassigned" +
                                  (string.IsNullOrEmpty(e.ToNurseName) ? " back to the assignment pool." : $" to {e.ToNurseName}."),
                        type    = 0, // Info
                        id      = e.CaseId,
                        url     = "/TriageNurse"
                    }, ct);
            }
        }

        // If a new nurse is assigned, notify the whole nurse group as well
        if (!string.IsNullOrEmpty(e.ToNurseName))
        {
            await _hub.Clients.Group(ClinicHub.GroupTriageNurses).SendAsync(
                "triageQueueChanged",
                new { caseId = e.CaseId, isCritical = false },
                ct);
        }
    }
}

// ═══════════════════════════════════════════════════════════════════════════════
// SHIFT EVENT HANDLERS
// ═══════════════════════════════════════════════════════════════════════════════

// ── NurseShiftStarted ───────────────────────────────────────────────────────

public class AuditLogHandler_NurseShiftStarted : IEventHandler<NurseShiftStartedEvent>
{
    private readonly ApplicationDbContext _db;
    public AuditLogHandler_NurseShiftStarted(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(NurseShiftStartedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "NurseShiftStarted",
            Description = $"Nurse {e.NurseName} started shift. Expected end: {e.ExpectedEndTime:dd MMM yyyy HH:mm} UTC.",
            EntityName  = "NurseShift",
            EntityId    = e.NurseProfileId.ToString(),
            UserId      = e.StartedByUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

public class SignalRHandler_NurseShiftStarted : IEventHandler<NurseShiftStartedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;

    public SignalRHandler_NurseShiftStarted(IHubContext<ClinicHub> hub) => _hub = hub;

    public async Task HandleAsync(NurseShiftStartedEvent e, CancellationToken ct = default)
    {
        // Push to receptionists: nurse is now available
        await _hub.Clients.Group(ClinicHub.GroupReceptionists).SendAsync(
            "nurseShiftStarted",
            new
            {
                nurseProfileId = e.NurseProfileId,
                nurseName      = e.NurseName,
                shiftEnd       = ClinicTime.Format(e.ExpectedEndTime)
            }, ct);
    }
}

// ── NurseShiftEnded ─────────────────────────────────────────────────────────

public class AuditLogHandler_NurseShiftEnded : IEventHandler<NurseShiftEndedEvent>
{
    private readonly ApplicationDbContext _db;
    public AuditLogHandler_NurseShiftEnded(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(NurseShiftEndedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "NurseShiftEnded",
            Description = $"Nurse {e.NurseName} ended shift. Unfinished assignments: {e.UnfinishedAssignmentCount}." +
                          (e.HasHandoverNotes ? " Handover notes recorded." : "") +
                          (e.HandoverToNurseName != null ? $" Handed over to {e.HandoverToNurseName}." : ""),
            EntityName  = "NurseShift",
            EntityId    = e.NurseProfileId.ToString(),
            UserId      = e.EndedByUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

public class NotificationHandler_NurseShiftEnded : IEventHandler<NurseShiftEndedEvent>
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public NotificationHandler_NurseShiftEnded(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public async Task HandleAsync(NurseShiftEndedEvent e, CancellationToken ct = default)
    {
        // Notify the nurse that their shift has ended
        var shiftEndMessage = e.UnfinishedAssignmentCount > 0
            ? $"Your shift has ended. You had {e.UnfinishedAssignmentCount} unfinished assignment(s)." +
              (e.HasHandoverNotes ? " Handover notes have been recorded." : "") +
              (e.HandoverToNurseName != null ? $" Assignments transferred to {e.HandoverToNurseName}." : "")
            : "Your shift has ended. All assignments were completed.";

        _db.Notifications.Add(new Notification
        {
            UserId    = e.NurseUserId,
            Title     = "Shift Ended",
            Message   = shiftEndMessage,
            Type      = NotificationType.Info,
            IsRead    = false,
            CreatedAt = DateTime.UtcNow
        });

        // Notify receptionists that the nurse's shift ended
        var receptionists = await _userManager.GetUsersInRoleAsync("Receptionist");
        foreach (var rec in receptionists)
        {
            _db.Notifications.Add(new Notification
            {
                UserId    = rec.Id,
                Title     = "Nurse Shift Ended",
                Message   = $"{e.NurseName} has ended their shift." +
                            (e.UnfinishedAssignmentCount > 0
                                ? $" {e.UnfinishedAssignmentCount} unfinished assignment(s) were handed over."
                                : ""),
                Type      = NotificationType.Info,
                IsRead    = false,
                CreatedAt = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync(ct);
    }
}

public class SignalRHandler_NurseShiftEnded : IEventHandler<NurseShiftEndedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;

    public SignalRHandler_NurseShiftEnded(IHubContext<ClinicHub> hub) => _hub = hub;

    public async Task HandleAsync(NurseShiftEndedEvent e, CancellationToken ct = default)
    {
        // Push to receptionists: nurse shift ended, update panel
        await _hub.Clients.Group(ClinicHub.GroupReceptionists).SendAsync(
            "nurseShiftEnded",
            new
            {
                nurseProfileId = e.NurseProfileId,
                nurseName      = e.NurseName,
                unfinishedCount = e.UnfinishedAssignmentCount
            }, ct);

        // Push to the nurse's per-user group: shift ended notification
        await _hub.Clients.Group(ClinicHub.UserGroup(e.NurseUserId)).SendAsync(
            "receiveNotification",
            new
            {
                title   = "Shift Ended",
                message = e.UnfinishedAssignmentCount > 0
                    ? $"Your shift has ended. {e.UnfinishedAssignmentCount} assignment(s) were handed over."
                    : "Your shift has ended. All assignments were completed.",
                type    = 0, // Info
                id      = 0,
                url     = "/TriageNurse"
            }, ct);
    }
}
