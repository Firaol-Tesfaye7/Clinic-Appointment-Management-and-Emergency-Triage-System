using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClinicAppointmentSystem.Handlers;

/// <summary>
/// Sets NeedsAttention = true and writes a ScheduleChangeNote on every
/// appointment that belongs to a changed schedule.
/// Staff see a warning badge on those appointments in the daily schedule view.
///
/// WHY THIS IS A HANDLER AND NOT IN THE SERVICE:
///   Flagging appointments is a side effect that does not need to be atomic
///   with the schedule deletion itself. If this handler fails, the schedule
///   is still deleted and the audit log still runs. The flag is informational —
///   it helps staff, but losing it doesn't corrupt the booking data.
/// </summary>
public class ScheduleChangedFlagHandler
    : IEventHandler<ScheduleChangedEvent>
{
    private readonly ApplicationDbContext _db;
    private readonly ILogger<ScheduleChangedFlagHandler> _logger;

    public ScheduleChangedFlagHandler(
        ApplicationDbContext db,
        ILogger<ScheduleChangedFlagHandler> logger)
    {
        _db     = db;
        _logger = logger;
    }

    public async Task HandleAsync(ScheduleChangedEvent e, CancellationToken ct = default)
    {
        var appointments = await _db.Appointments
            .Where(a => e.AffectedAppointmentIds.Contains(a.Id))
            .ToListAsync(ct);

        foreach (var appt in appointments)
        {
            appt.NeedsAttention    = true;
            appt.ScheduleChangeNote =
                $"Doctor {e.DoctorName}'s schedule on {e.ScheduleDate:dd MMM yyyy} " +
                $"was changed on {e.OccurredAtUtc:dd MMM yyyy HH:mm} UTC. " +
                $"Reason: {e.ChangeReason}. Please confirm this appointment.";
            appt.UpdatedAt = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync(ct);

        _logger.LogInformation(
            "[ScheduleChangedFlagHandler] Flagged {Count} appointment(s) for schedule {ScheduleId}.",
            appointments.Count, e.ScheduleId);
    }
}
