using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClinicAppointmentSystem.Services;

// ═══════════════════════════════════════════════════════════════════════════════
// APPOINTMENT BACKGROUND SERVICES — Phase 6
//
// TWO HOSTED SERVICES, each a separate class:
//   1. ReminderBackgroundService   — sends 24-hour and 1-hour reminders
//   2. NoShowBackgroundService     — marks missed appointments as NoShow
//
// SINGLETON PATTERN:
//   BackgroundService is registered as a singleton by ASP.NET.
//   DbContext and IEventDispatcher are scoped.  We use IServiceScopeFactory to
//   create a fresh scope per run — NEVER inject scoped services into the ctor.
//
// FAILURE ISOLATION:
//   Each run is wrapped in try/catch.  A transient DB error or a single bad
//   appointment never stops the service.  The error is logged; the next tick
//   will try again (catch-up on restart is automatic because the query re-runs
//   the same predicates — if an appointment was never processed it will be found).
//
// IDEMPOTENCY:
//   Reminder service: Reminder24hSentAt / Reminder1hSentAt columns on Appointment.
//     The query includes "AND Reminder24hSentAt IS NULL".
//     SaveChanges sets the column BEFORE dispatching the event, so even if the
//     process crashes mid-dispatch the reminder is never re-sent on restart.
//   NoShow service:   The query includes "AND Status IN (Pending, Confirmed)".
//     Once an appointment is NoShow the query never returns it again.
//
// DISPATCH AFTER SAVE:
//   Events are dispatched ONLY after SaveChangesAsync succeeds.
//   If SaveChanges fails the flag is not set and the event is not raised.
//   The appointment will be picked up again on the next tick.
//
// CONCURRENCY (NoShow only):
//   We set Status = NoShow using the RowVersion concurrency token.
//   If a doctor changes the status at the same moment, SaveChanges throws
//   DbUpdateConcurrencyException. We catch it, log "skipped (concurrent change)",
//   clear the tracker, and move on — the doctor's update wins.
//
// RUN INSIDE WEB PROCESS:
//   Both services run inside the same ASP.NET process as the web app.
//   When the app is stopped (Ctrl+C, IIS recycle, k8s pod termination) the
//   CancellationToken passed to ExecuteAsync is cancelled, the PeriodicTimer
//   exits, and the service shuts down gracefully (no appointments are left
//   half-processed because SaveChanges is atomic).
//
//   If the process stops between ticks, the next restart re-queries and catches
//   up: any appointment that was never flagged is still in the query result set.
// ═══════════════════════════════════════════════════════════════════════════════

// ─────────────────────────────────────────────────────────────────────────────
// 1. REMINDER BACKGROUND SERVICE
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Periodically finds Pending/Confirmed appointments that are due for a
/// 24-hour or 1-hour reminder and dispatches AppointmentReminderDueEvent.
///
/// Idempotency: Reminder24hSentAt and Reminder1hSentAt are set before dispatch.
/// </summary>
public class ReminderBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly BackgroundServiceOptions _opts;
    private readonly ILogger<ReminderBackgroundService> _logger;

    public ReminderBackgroundService(
        IServiceScopeFactory scopeFactory,
        IOptions<BackgroundServiceOptions> opts,
        ILogger<ReminderBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _opts         = opts.Value;
        _logger       = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "[ReminderService] Started. Interval={Interval}s, " +
            "24h window={W24}min, 1h window={W1}min.",
            _opts.ReminderIntervalSeconds,
            _opts.Reminder24hWindowMinutes,
            _opts.Reminder1hWindowMinutes);

        using var timer = new PeriodicTimer(
            TimeSpan.FromSeconds(_opts.ReminderIntervalSeconds));

        // ExecuteAsync is called once on startup. Loop until cancellation.
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                // Shutdown requested — exit the loop cleanly without logging an error.
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "[ReminderService] Unhandled exception in run. Will retry next tick.");
            }
        }

        _logger.LogInformation("[ReminderService] Stopped.");
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        // ── ONE scope just for the read query ────────────────────────────────
        // Disposing after the read means no tracked Appointment entities exist
        // when we open per-appointment scopes below.  A save failure on one
        // appointment therefore cannot corrupt another appointment's state.
        List<int> candidateIds;

        {
            await using var readScope = _scopeFactory.CreateAsyncScope();
            var readDb    = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var readClock = readScope.ServiceProvider.GetRequiredService<IClockService>();

            var clinicNow       = readClock.ClinicNow();
            var today           = DateOnly.FromDateTime(clinicNow);
            var upperDate       = DateOnly.FromDateTime(clinicNow.AddMinutes(
                Math.Max(_opts.Reminder24hWindowMinutes, _opts.Reminder1hWindowMinutes)));
            var clinicTimeOfDay = TimeOnly.FromDateTime(clinicNow);

            // Select IDs only — no navigation load needed for the pre-filter.
            // What runs IN SQL:
            //   Status IN (0,1)
            //   AND ScheduleDate IN [today, upperDate]
            //   AND (ScheduleDate > today OR StartTime > clinicTimeOfDay)  -- slot not yet started
            //   AND (Reminder24hSentAt IS NULL OR Reminder1hSentAt IS NULL)
            //   ORDER BY ScheduleDate, StartTime
            //   FETCH NEXT BatchSize ROWS ONLY
            candidateIds = await readDb.Appointments
                .Where(a =>
                    (a.Status == AppointmentStatus.Pending ||
                     a.Status == AppointmentStatus.Confirmed) &&
                    a.DoctorSchedule.ScheduleDate >= today &&
                    a.DoctorSchedule.ScheduleDate <= upperDate &&
                    (a.DoctorSchedule.ScheduleDate > today ||
                     a.StartTime > clinicTimeOfDay) &&
                    (a.Reminder24hSentAt == null || a.Reminder1hSentAt == null))
                .OrderBy(a => a.DoctorSchedule.ScheduleDate)
                    .ThenBy(a => a.StartTime)
                .Take(_opts.BatchSize)
                .Select(a => a.Id)
                .ToListAsync(ct);
        }
        // readScope disposed — no tracked state.

        int found = candidateIds.Count, processed = 0, skipped = 0;

        foreach (var apptId in candidateIds)
        {
            // ── Fresh scope per appointment ───────────────────────────────────
            // A save failure (or nothing-to-send) on this appointment cannot
            // affect the DbContext tracking state of any other appointment.
            await using var apptScope = _scopeFactory.CreateAsyncScope();
            var db         = apptScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var clock      = apptScope.ServiceProvider.GetRequiredService<IClockService>();
            var dispatcher = apptScope.ServiceProvider.GetRequiredService<IEventDispatcher>();

            // Re-read clinicNow so a long batch does not drift against window edges.
            var clinicNow = clock.ClinicNow();
            var w24Upper  = clinicNow.AddMinutes(_opts.Reminder24hWindowMinutes);
            var w1Upper   = clinicNow.AddMinutes(_opts.Reminder1hWindowMinutes);

            // Reload the appointment fresh in this scope (status may have changed
            // between the read-query scope and now — e.g. patient cancelled it).
            var appt = await db.Appointments
                .Include(a => a.Patient).ThenInclude(p => p.User)
                .Include(a => a.Doctor).ThenInclude(d => d.User)
                .Include(a => a.DoctorSchedule)
                .Include(a => a.MedicalService)
                .FirstOrDefaultAsync(a => a.Id == apptId, ct);

            if (appt == null ||
                (appt.Status != AppointmentStatus.Pending &&
                 appt.Status != AppointmentStatus.Confirmed))
            {
                skipped++;
                continue;
            }

            var slotStart = appt.DoctorSchedule.ScheduleDate
                .ToDateTime(appt.StartTime);

            bool withinSlotFuture = slotStart > clinicNow;
            bool withinW1  = withinSlotFuture && slotStart <= w1Upper;
            bool withinW24 = withinSlotFuture && slotStart <= w24Upper;

            bool send1h  = withinW1  && appt.Reminder1hSentAt  == null;
            bool send24h = withinW24 && appt.Reminder24hSentAt == null && !withinW1;

            if (!send24h && !send1h) { skipped++; continue; }

            if (send1h)
            {
                var sent = await SendReminderAsync(appt, 1, db, dispatcher, ct);
                if (sent) processed++;
            }
            if (send24h)
            {
                // Re-read the flag from the same tracked entity — send1h cannot have
                // set Reminder24hSentAt (they are separate columns), and send24h is
                // already false when withinW1 is true, so this branch only runs when
                // the 24h window is active and the 1h window is NOT.
                var sent = await SendReminderAsync(appt, 24, db, dispatcher, ct);
                if (sent) processed++;
            }
            // apptScope disposes here.
        }

        _logger.LogInformation(
            "[ReminderService] Run complete. Found={Found}, Processed={Processed}, Skipped={Skipped}.",
            found, processed, skipped);
    }

    /// <summary>
    /// Sets the reminder flag column, calls SaveChangesAsync, then dispatches
    /// the event — in that order.  Returns true only if SaveChanges succeeded
    /// (i.e. the row was actually written to the database).
    ///
    /// The <paramref name="db"/> passed in belongs to the per-appointment scope,
    /// so a failure here (save or dispatch exception) does not affect any other
    /// appointment's tracked state.
    /// </summary>
    private async Task<bool> SendReminderAsync(
        Appointment appt,
        int windowHours,
        ApplicationDbContext db,
        IEventDispatcher dispatcher,
        CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (windowHours == 24)
            appt.Reminder24hSentAt = now;
        else
            appt.Reminder1hSentAt = now;
        appt.UpdatedAt = now;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex,
                "[ReminderService] Failed to save reminder flag for appointment {Id}. Skipping.",
                appt.Id);
            // No ChangeTracker.Clear() needed — the caller disposes the scope.
            return false;
        }

        // SaveChanges succeeded: the flag is now in the database.
        // Dispatch only after the write is confirmed.
        await dispatcher.DispatchAsync(new AppointmentReminderDueEvent
        {
            AppointmentId       = appt.Id,
            AppointmentNumber   = appt.AppointmentNumber,
            PatientUserId       = appt.Patient.UserId,
            PatientName         = appt.Patient.User.FullName,
            DoctorUserId        = appt.Doctor.UserId,
            DoctorName          = $"Dr. {appt.Doctor.User.FullName}",
            ServiceName         = appt.MedicalService.Name,
            AppointmentDate     = appt.DoctorSchedule.ScheduleDate,
            StartTime           = appt.StartTime,
            EndTime             = appt.EndTime,
            ReminderWindowHours = windowHours
        }, ct);

        return true;
    }
}

// ─────────────────────────────────────────────────────────────────────────────
// 2. NO-SHOW BACKGROUND SERVICE
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Periodically finds Pending/Confirmed appointments whose end time +
/// grace period has passed and that were never checked in, and marks them
/// NoShow. Dispatches AppointmentMissedEvent after each save.
///
/// Concurrency: uses RowVersion on Appointment. A doctor's simultaneous status
/// change wins and the service skips that row, logging it.
///
/// Slot freed? No. Past slots cannot be rebooked because the booking page
/// enforces min="today" on the date input and GetAvailableSlots only returns
/// start times that are not in the past. Freeing them would only add noise to the
/// SignalR booking-group push without any bookable result.
/// </summary>
public class NoShowBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly BackgroundServiceOptions _opts;
    private readonly ILogger<NoShowBackgroundService> _logger;

    public NoShowBackgroundService(
        IServiceScopeFactory scopeFactory,
        IOptions<BackgroundServiceOptions> opts,
        ILogger<NoShowBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _opts         = opts.Value;
        _logger       = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "[NoShowService] Started. Interval={Interval}s, GracePeriod={Grace}min.",
            _opts.NoShowIntervalSeconds, _opts.NoShowGracePeriodMinutes);

        using var timer = new PeriodicTimer(
            TimeSpan.FromSeconds(_opts.NoShowIntervalSeconds));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                // Shutdown requested — exit the loop cleanly without logging an error.
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "[NoShowService] Unhandled exception in run. Will retry next tick.");
            }
        }

        _logger.LogInformation("[NoShowService] Stopped.");
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        // ── ONE scope just for the read query ────────────────────────────────
        // We open a separate short-lived scope to fetch the candidate list, then
        // dispose it. Each appointment is then processed in its own independent
        // scope so a concurrency failure on appointment N cannot corrupt the
        // tracked state of appointments N+1…N+k.
        List<int> candidateIds;

        {
            await using var readScope = _scopeFactory.CreateAsyncScope();
            var readDb    = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var readClock = readScope.ServiceProvider.GetRequiredService<IClockService>();

            var clinicNow = readClock.ClinicNow();
            var today     = DateOnly.FromDateTime(clinicNow);
            var graceSpan = TimeSpan.FromMinutes(_opts.NoShowGracePeriodMinutes);
            var deadlineCutoff = TimeOnly.FromDateTime(clinicNow - graceSpan);

            // Select only the IDs in SQL — lightweight, no Include navigation load.
            // Each ID is processed in its own scope below, so there is no shared
            // DbContext state across appointments.
            candidateIds = await readDb.Appointments
                .Where(a =>
                    (a.Status == AppointmentStatus.Pending ||
                     a.Status == AppointmentStatus.Confirmed) &&
                    a.DoctorSchedule.ScheduleDate <= today &&
                    (a.DoctorSchedule.ScheduleDate < today ||
                     a.EndTime <= deadlineCutoff))
                .OrderBy(a => a.DoctorSchedule.ScheduleDate)
                    .ThenBy(a => a.StartTime)
                .Take(_opts.BatchSize)
                .Select(a => a.Id)
                .ToListAsync(ct);
        }
        // readScope disposed here — no tracked state remains.

        int found = candidateIds.Count, processed = 0, skipped = 0;

        foreach (var apptId in candidateIds)
        {
            // ── Fresh scope per appointment ───────────────────────────────────
            // If this appointment's SaveChanges fails (concurrency, transient error),
            // clearing or disposing this scope has no effect on any other appointment.
            await using var apptScope = _scopeFactory.CreateAsyncScope();
            var db         = apptScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var clock      = apptScope.ServiceProvider.GetRequiredService<IClockService>();
            var dispatcher = apptScope.ServiceProvider.GetRequiredService<IEventDispatcher>();

            // Re-read clinicNow in this scope so a long batch doesn't drift.
            var clinicNow  = clock.ClinicNow();

            // Reload the appointment fresh in this scope (includes all navigations
            // needed for the event payload and the deadline check).
            var appt = await db.Appointments
                .Include(a => a.Patient).ThenInclude(p => p.User)
                .Include(a => a.Doctor).ThenInclude(d => d.User)
                .Include(a => a.DoctorSchedule)
                .FirstOrDefaultAsync(a => a.Id == apptId, ct);

            // Could have been checked-in / completed between the read query and now.
            if (appt == null ||
                (appt.Status != AppointmentStatus.Pending &&
                 appt.Status != AppointmentStatus.Confirmed))
            {
                skipped++;
                continue;
            }

            // ── C# belt-and-suspenders deadline check ─────────────────────────
            // The SQL filter already excludes future slots; this double-checks with
            // exact DateTime arithmetic to handle midnight wrap-around and any
            // clock drift between the read scope and this scope.
            var slotEnd  = appt.DoctorSchedule.ScheduleDate
                               .ToDateTime(appt.EndTime);  // local clinic time
            var deadline = slotEnd.AddMinutes(_opts.NoShowGracePeriodMinutes);

            if (clinicNow < deadline)
            {
                // Grace not yet elapsed — this happens when the slot is on today and
                // the clinic clock ticked forward past deadlineCutoff between the
                // read query and now but the grace period has not fully elapsed.
                skipped++;
                continue;
            }

            // Capture snapshot for the event payload BEFORE mutation.
            var patientUserId = appt.Patient.UserId;
            var patientName   = appt.Patient.User.FullName;
            var doctorUserId  = appt.Doctor.UserId;
            var doctorName    = $"Dr. {appt.Doctor.User.FullName}";
            var schedDate     = appt.DoctorSchedule.ScheduleDate;
            var startTime     = appt.StartTime;
            var endTime       = appt.EndTime;
            var apptNo        = appt.AppointmentNumber;

            appt.Status             = AppointmentStatus.NoShow;
            appt.NeedsAttention     = false;
            appt.ScheduleChangeNote = null;
            appt.UpdatedAt          = DateTime.UtcNow;

            // NOTE: We do NOT free the slot — past slots cannot be rebooked.
            // See class-level comment for the full rationale.

            try
            {
                // EF uses the Appointment RowVersion concurrency token.
                // If a doctor changed Status between our reload and this save,
                // EF sees a RowVersion mismatch and throws.
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Doctor's update wins. Disposing apptScope discards this context
                // cleanly — no effect on any other appointment's scope.
                _logger.LogWarning(
                    "[NoShowService] Skipped appointment {Id} ({Ref}): " +
                    "concurrent status change (RowVersion conflict). Doctor's update wins.",
                    apptId, apptNo);
                skipped++;
                continue;
                // apptScope disposes here — no ChangeTracker.Clear() needed.
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex,
                    "[NoShowService] Failed to save NoShow for appointment {Id}. Skipping.",
                    apptId);
                skipped++;
                continue;
            }

            // ── Dispatch ONLY after SaveChanges confirmed the write ───────────
            // SaveChanges succeeded (no exception, rows were actually written)
            // so the appointment is now NoShow in the database.
            await dispatcher.DispatchAsync(new AppointmentMissedEvent
            {
                AppointmentId     = apptId,
                AppointmentNumber = apptNo,
                PatientUserId     = patientUserId,
                PatientName       = patientName,
                DoctorUserId      = doctorUserId,
                DoctorName        = doctorName,
                AppointmentDate   = schedDate,
                StartTime         = startTime,
                EndTime           = endTime,
                ChangedByUserId   = null   // System actor
            }, ct);

            processed++;
            // apptScope disposes here — tracked state for this appointment is gone.
        }

        _logger.LogInformation(
            "[NoShowService] Run complete. Found={Found}, Processed={Processed}, Skipped={Skipped}.",
            found, processed, skipped);
    }
}
