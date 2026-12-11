using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.Services;
using Microsoft.EntityFrameworkCore;

namespace ClinicAppointmentSystem.Services;

/// <summary>
/// Safety net for stalled nurse assessments. A NON-CRITICAL case that has been
/// WithNurse for longer than TriageEscalationRules.NurseAssessmentTimeoutMinutes
/// would otherwise be stuck forever (no timeout existed). This service:
///
///   1. releases the nurse's open assignment (nurse availability restored),
///   2. returns the case to AwaitingNurse (the receptionist reassignment pool),
///   3. dispatches NurseAssessmentTimedOutEvent → audit + receptionist
///      notification + live SignalR push, so the receptionist can reassign it
///      (or a doctor can take it — AwaitingNurse cases past the 10-minute
///      escalation window are takeable).
///
/// CRITICAL cases are NEVER timed out: doctors can already take them over at
/// any nurse stage (TriageEscalationRules.DoctorMayTake), and that bypass must
/// stay the only critical path.
/// </summary>
public class TriageAssessmentTimeoutService : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<TriageAssessmentTimeoutService> _log;

    public TriageAssessmentTimeoutService(IServiceScopeFactory scopes, ILogger<TriageAssessmentTimeoutService> log)
    {
        _scopes = scopes;
        _log    = log;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await WaitSafe(timer, ct))
        {
            try { await RunOnceAsync(ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.LogError(ex, "Triage assessment timeout run failed; will retry next tick.");
            }
        }
    }

    private static async Task<bool> WaitSafe(PeriodicTimer t, CancellationToken ct)
    {
        try { return await t.WaitForNextTickAsync(ct); }
        catch (OperationCanceledException) { return false; }
    }

    internal async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var db       = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var nurseSvc = scope.ServiceProvider.GetRequiredService<ITriageNurseService>();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IEventDispatcher>();

        var cutoff = DateTime.UtcNow.AddMinutes(-TriageEscalationRules.NurseAssessmentTimeoutMinutes);
        var stalled = await db.TriageCases
            .Include(t => t.AssignedNurse).ThenInclude(n => n.User)
            .Where(t => t.Status == TriageCaseStatus.WithNurse
                     && t.AssignedPriority != TriagePriority.Critical
                     && t.NurseAcceptedAt != null
                     && t.NurseAcceptedAt <= cutoff)
            .ToListAsync(ct);

        foreach (var t in stalled)
        {
            var nurseName  = t.AssignedNurse?.User?.FullName ?? "unknown nurse";
            var nurseUserId = t.AssignedNurse?.UserId ?? "";
            var nurseProfileId = t.AssignedNurseProfileId ?? 0;
            var acceptedAt = t.NurseAcceptedAt ?? DateTime.UtcNow;

            // 1+2: release the assignment and return the case to the pool.
            var (ok, error) = await nurseSvc.ReleaseNurseAsync(
                t.Id,
                $"Assessment timed out after {TriageEscalationRules.NurseAssessmentTimeoutMinutes} minutes — case returned to the assignment pool.",
                "system:assessment-timeout",
                "Triage system (assessment timeout)");

            if (!ok)
            {
                _log.LogWarning(
                    "[AssessmentTimeout] Could not release stalled case {CaseNumber}: {Error}",
                    t.CaseNumber, error);
                continue;
            }

            // 3: notify (audit + receptionist notification + SignalR).
            await dispatcher.DispatchAsync(new NurseAssessmentTimedOutEvent
            {
                CaseId           = t.Id,
                CaseNumber       = t.CaseNumber,
                PatientName      = t.DisplayName,
                NurseProfileId   = nurseProfileId,
                NurseUserId      = nurseUserId,
                NurseName         = nurseName,
                AssignedPriority  = t.AssignedPriority,
                NurseAcceptedAt  = acceptedAt
            });

            _log.LogInformation(
                "[AssessmentTimeout] Case {CaseNumber} ({Priority}) returned to AwaitingNurse after {Minutes} min with nurse {Nurse}.",
                t.CaseNumber, t.AssignedPriority,
                TriageEscalationRules.NurseAssessmentTimeoutMinutes, nurseName);
        }
    }
}
