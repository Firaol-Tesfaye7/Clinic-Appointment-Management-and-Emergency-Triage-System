using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Hubs;
using ClinicAppointmentSystem.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace ClinicAppointmentSystem.Handlers;

// ═════════════════════════════════════════════════════════════════════════════
// TriageVitalReadingRecorded — audit trail for clinical vital-sign writes
// (doctor AddVitalReading + nurse/doctor reassessments). The nurse's full
// assessment is audited via NurseAssessmentCompletedEvent instead.
// ═════════════════════════════════════════════════════════════════════════════

public class AuditLogHandler_TriageVitalReadingRecorded
    : IEventHandler<TriageVitalReadingRecordedEvent>
{
    private readonly ApplicationDbContext _db;
    public AuditLogHandler_TriageVitalReadingRecorded(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(TriageVitalReadingRecordedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "TriageVitalReadingRecorded",
            Description = $"{e.RecordedByName} recorded a {(e.IsReassessment ? "reassessment" : "vital-sign reading")} " +
                          $"for triage case {e.CaseNumber} ({e.PatientName}).",
            EntityName  = "TriageCase",
            EntityId    = e.CaseId.ToString(),
            UserId      = e.RecordedByUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

// ═════════════════════════════════════════════════════════════════════════════
// NurseAssessmentTimedOut — a stalled non-critical assessment was returned to
// the receptionist assignment pool by the timeout background service.
// ═════════════════════════════════════════════════════════════════════════════

public class AuditLogHandler_NurseAssessmentTimedOut
    : IEventHandler<NurseAssessmentTimedOutEvent>
{
    private readonly ApplicationDbContext _db;
    public AuditLogHandler_NurseAssessmentTimedOut(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(NurseAssessmentTimedOutEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "NurseAssessmentTimedOut",
            Description = $"Nurse {e.NurseName} accepted case {e.CaseNumber} ({e.PatientName}) at " +
                          $"{e.NurseAcceptedAt:dd MMM HH:mm} UTC but the assessment was not submitted within " +
                          $"{ClinicAppointmentSystem.Services.TriageEscalationRules.NurseAssessmentTimeoutMinutes} minutes. " +
                          "The case was returned to the assignment pool for reassignment.",
            EntityName  = "TriageCase",
            EntityId    = e.CaseId.ToString(),
            UserId      = "system:assessment-timeout",
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

public class NotificationHandler_NurseAssessmentTimedOut
    : IEventHandler<NurseAssessmentTimedOutEvent>
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public NotificationHandler_NurseAssessmentTimedOut(
        ApplicationDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public async Task HandleAsync(NurseAssessmentTimedOutEvent e, CancellationToken ct = default)
    {
        // All receptionists must reassign the returned case.
        var receptionists = await _userManager.GetUsersInRoleAsync("Receptionist");
        foreach (var rec in receptionists)
        {
            _db.Notifications.Add(new Notification
            {
                UserId    = rec.Id,
                Title     = "Stalled Triage Assessment — Reassign Needed",
                Message   = $"Case {e.CaseNumber} ({e.PatientName}) was with nurse {e.NurseName} for more than " +
                            $"{ClinicAppointmentSystem.Services.TriageEscalationRules.NurseAssessmentTimeoutMinutes} minutes " +
                            "without a submitted assessment. The case is back in the assignment pool — please reassign it.",
                Type      = NotificationType.Warning,
                ActionUrl = $"/Receptionist/NurseAssignment",
                IsRead    = false,
                CreatedAt = DateTime.UtcNow
            });
        }

        // The stalled nurse should know too.
        if (!string.IsNullOrEmpty(e.NurseUserId))
        {
            _db.Notifications.Add(new Notification
            {
                UserId    = e.NurseUserId,
                Title     = "Assessment Timed Out",
                Message   = $"Case {e.CaseNumber} ({e.PatientName}) was taken back after the assessment window elapsed. " +
                            "If you were still working on it, contact the reception desk.",
                Type      = NotificationType.Warning,
                IsRead    = false,
                CreatedAt = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync(ct);
    }
}

public class SignalRHandler_NurseAssessmentTimedOut
    : IEventHandler<NurseAssessmentTimedOutEvent>
{
    private readonly IHubContext<ClinicHub> _hub;
    private readonly ILogger<SignalRHandler_NurseAssessmentTimedOut> _logger;

    public SignalRHandler_NurseAssessmentTimedOut(
        IHubContext<ClinicHub> hub, ILogger<SignalRHandler_NurseAssessmentTimedOut> logger)
    {
        _hub = hub;
        _logger = logger;
    }

    public async Task HandleAsync(NurseAssessmentTimedOutEvent e, CancellationToken ct = default)
    {
        // Receptionist assignment panel + queue refresh
        await _hub.Clients.Group(ClinicHub.GroupReceptionists).SendAsync(
            "nurseQueueChanged", new { caseId = e.CaseId }, ct);

        // Doctor/staff triage queue refresh (the case is back in AwaitingNurse)
        await _hub.Clients.Group(ClinicHub.GroupStaff).SendAsync(
            "triageQueueChanged", new { caseId = e.CaseId, isCritical = false }, ct);

        // The stalled nurse gets a personal notification.
        if (!string.IsNullOrEmpty(e.NurseUserId))
        {
            await _hub.Clients.Group(ClinicHub.UserGroup(e.NurseUserId)).SendAsync(
                "receiveNotification",
                new
                {
                    title   = "Assessment Timed Out",
                    message = $"Case {e.CaseNumber} was returned to the assignment pool.",
                    type    = 2, // Warning
                    id      = e.CaseId,
                    url     = "/TriageNurse"
                }, ct);
        }

        _logger.LogInformation(
            "[SignalR] AssessmentTimedOut: case {CaseId} returned to the assignment pool.", e.CaseId);
    }
}

// ═════════════════════════════════════════════════════════════════════════════
// NurseAssignmentReassigned — the nurse a case was taken AWAY from gets a
// personal notification (previously only a generic group push existed, so the
// released nurse could miss the change entirely).
// ═════════════════════════════════════════════════════════════════════════════

public class NotificationHandler_NurseAssignmentReassigned
    : IEventHandler<NurseAssignmentReassignedEvent>
{
    private readonly ApplicationDbContext _db;

    public NotificationHandler_NurseAssignmentReassigned(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(NurseAssignmentReassignedEvent e, CancellationToken ct = default)
    {
        if (!e.FromNurseProfileId.HasValue) return; // came from the unassigned pool

        var fromNurseUserId = await _db.NurseProfiles
            .Where(n => n.Id == e.FromNurseProfileId.Value)
            .Select(n => n.UserId)
            .FirstOrDefaultAsync(ct);
        if (string.IsNullOrEmpty(fromNurseUserId)) return;

        _db.Notifications.Add(new Notification
        {
            UserId    = fromNurseUserId,
            Title     = "Case Reassigned Away From You",
            Message   = $"Case {e.CaseNumber} ({e.PatientName}) was reassigned" +
                        (string.IsNullOrEmpty(e.ToNurseName)
                            ? " back to the assignment pool."
                            : $" to {e.ToNurseName}.") +
                        $" Reason: {e.Reason}",
            Type      = NotificationType.Info,
            ActionUrl = $"/TriageNurse",
            IsRead    = false,
            CreatedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
    }
}
