using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Models;
using Microsoft.EntityFrameworkCore;

namespace ClinicAppointmentSystem.Services;

/// <summary>
/// Closes nurse shifts whose expected end time has passed and who hold no unfinished assignment,
/// so a nurse who forgets to "end shift" is not offered to the receptionist after going home.
/// Nurses still holding assignments are left alone (they must hand over explicitly).
/// </summary>
public class NurseShiftExpiryService : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<NurseShiftExpiryService> _log;
    public NurseShiftExpiryService(IServiceScopeFactory scopes, ILogger<NurseShiftExpiryService> log)
    { _scopes = scopes; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await WaitSafe(timer, ct))
        {
            try { await RunOnceAsync(ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            { _log.LogError(ex, "Nurse shift expiry run failed; will retry next tick."); }
        }
    }

    private static async Task<bool> WaitSafe(PeriodicTimer t, CancellationToken ct)
    { try { return await t.WaitForNextTickAsync(ct); } catch (OperationCanceledException) { return false; } }

    internal async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var now = DateTime.UtcNow;
        var expired = await db.NurseShifts.Include(s => s.Nurse)
            .Where(s => s.Status == NurseShiftStatus.Active && s.ActualEndTime == null && s.ExpectedEndTime < now)
            .ToListAsync(ct);
        foreach (var shift in expired)
        {
            var busy = await db.NurseAssignments.AnyAsync(a => a.NurseProfileId == shift.NurseProfileId &&
                (a.Status == NurseAssignmentStatus.Assigned || a.Status == NurseAssignmentStatus.Accepted ||
                 a.Status == NurseAssignmentStatus.AssessmentInProgress), ct);
            if (busy) continue;
            shift.Status = NurseShiftStatus.Ended;
            shift.ActualEndTime = now;
            shift.HandoverNotes ??= "Shift ended automatically at its scheduled end time.";
            shift.UpdatedAt = now;
            shift.Nurse.Availability = NurseAvailabilityStatus.Unavailable;
            shift.Nurse.UpdatedAt = now;
        }
        if (expired.Count > 0)
        {
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { _log.LogInformation("Shift expiry skipped due to concurrent change."); }
        }
    }
}
