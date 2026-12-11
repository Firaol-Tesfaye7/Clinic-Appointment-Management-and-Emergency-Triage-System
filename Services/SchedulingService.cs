using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.ViewModels.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClinicAppointmentSystem.Services;

public class SchedulingService : ISchedulingService
{
    private readonly ApplicationDbContext _db;
    private readonly IEventDispatcher _dispatcher;
    private readonly IClockService _clock;
    private readonly ILogger<SchedulingService> _logger;

    public SchedulingService(
        ApplicationDbContext db,
        IEventDispatcher dispatcher,
        IClockService clock,
        ILogger<SchedulingService> logger)
    {
        _db         = db;
        _dispatcher = dispatcher;
        _clock      = clock;
        _logger     = logger;
    }

    // ── Queries ───────────────────────────────────────────────────────────────

    public async Task<IList<DoctorSchedule>> GetAllSchedulesAsync()
    {
        return await _db.DoctorSchedules
            .Include(s => s.Doctor).ThenInclude(d => d.User)
            .Include(s => s.Doctor).ThenInclude(d => d.Department)
            .OrderByDescending(s => s.ScheduleDate)
            .ToListAsync();
    }

    public async Task<IList<DoctorSchedule>> GetSchedulesByDoctorAsync(int doctorProfileId)
    {
        return await _db.DoctorSchedules
            .Where(s => s.DoctorProfileId == doctorProfileId)
            .OrderByDescending(s => s.ScheduleDate)
            .ToListAsync();
    }

    public async Task<IList<DoctorSchedule>> GetUpcomingSchedulesForDoctorAsync(int doctorProfileId)
    {
        var today = DateOnly.FromDateTime(_clock.ClinicNow());
        return await _db.DoctorSchedules
            .Where(s => s.DoctorProfileId == doctorProfileId
                     && s.ScheduleDate >= today
                     && s.IsAvailable
                     && (s.ApprovalStatus == ScheduleApprovalStatus.Approved
                         || s.ApprovalStatus == ScheduleApprovalStatus.AutoApproved))
            .OrderBy(s => s.ScheduleDate)
            .ToListAsync();
    }

    public async Task<DoctorSchedule?> GetScheduleByIdAsync(int scheduleId)
    {
        return await _db.DoctorSchedules
            .Include(s => s.Doctor).ThenInclude(d => d.User)
            .Include(s => s.Doctor).ThenInclude(d => d.Department)
            .Include(s => s.Appointments)
                .ThenInclude(a => a.Patient).ThenInclude(p => p.User)
            .Include(s => s.Appointments)
                .ThenInclude(a => a.MedicalService)
            .FirstOrDefaultAsync(s => s.Id == scheduleId);
    }

    // ── Create schedule + generate slots ──────────────────────────────────────

    public async Task<(bool Success, string? Error, DoctorSchedule? Schedule)>
        CreateScheduleWithSlotsAsync(CreateScheduleViewModel vm)
    {
        // 1. Validate times
        if (vm.EndTime <= vm.StartTime)
            return (false, "End time must be after start time.", null);

        // 1b. Reject past schedules: today is the earliest allowed date, and
        // a same-day window must start now or later (never in the past).
        var clinicNow = _clock.ClinicNow();
        var today     = DateOnly.FromDateTime(clinicNow);
        if (vm.ScheduleDate < today)
            return (false, "Schedule date cannot be in the past.", null);
        if (vm.ScheduleDate == today && vm.StartTime < TimeOnly.FromDateTime(clinicNow))
            return (false, "For a same-day schedule the start time must be now or later.", null);

        // 2. Check no duplicate schedule for this doctor+date
        var exists = await _db.DoctorSchedules.AnyAsync(
            s => s.DoctorProfileId == vm.DoctorProfileId
              && s.ScheduleDate    == vm.ScheduleDate);

        if (exists)
            return (false,
                $"A schedule already exists for this doctor on {vm.ScheduleDate:dd MMM yyyy}. " +
                 "Delete it first before creating a new one.", null);

        // 3. Build the schedule entity (interval booking — no pre-generated slots)
        var schedule = new DoctorSchedule
        {
            DoctorProfileId    = vm.DoctorProfileId,
            ScheduleDate       = vm.ScheduleDate,
            StartTime          = vm.StartTime,
            EndTime            = vm.EndTime,
            SlotDurationMinutes = vm.SlotDurationMinutes,
            IsAvailable        = true,
            Notes              = vm.Notes,
            ApprovalStatus     = ScheduleApprovalStatus.AutoApproved,
            CreatedAt          = DateTime.UtcNow
        };

        // 4. Save (no slot generation — interval booking creates appointments dynamically)
        _db.DoctorSchedules.Add(schedule);
        await _db.SaveChangesAsync();

        return (true, null, schedule);
    }

    // ── Delete schedule ───────────────────────────────────────────────────────

    public async Task<(bool Success, string? Error, IList<string> AffectedAppointments)>
        DeleteScheduleAsync(int scheduleId)
    {
        var schedule = await _db.DoctorSchedules
            .Include(s => s.Doctor).ThenInclude(d => d.User)
            .Include(s => s.Appointments)
            .FirstOrDefaultAsync(s => s.Id == scheduleId);

        if (schedule == null)
            return (false, "Schedule not found.", []);

        // Find active appointments on this schedule
        var activeAppointments = schedule.Appointments
            .Where(a => a.Status != AppointmentStatus.Cancelled
                     && a.Status != AppointmentStatus.NoShow)
            .ToList();

        var activeAppointmentNumbers = activeAppointments
            .Select(a => a.AppointmentNumber)
            .ToList();

        if (activeAppointmentNumbers.Any())
        {
            // BLOCKED: do NOT raise ScheduleChanged. The schedule was not changed.
            // Staff must cancel the appointments first, then delete.
            return (false,
                "Cannot delete schedule because it has active appointments. " +
                "Please cancel those appointments first, then delete the schedule.",
                activeAppointmentNumbers);
        }

        _db.DoctorSchedules.Remove(schedule);
        await _db.SaveChangesAsync();

        return (true, null, []);
    }

    // ── Mark schedule unavailable (a real change that raises ScheduleChanged) ─

    public async Task<(bool Success, string? Error, IList<AffectedAppointmentSummary> Affected)>
        MarkUnavailableAsync(int scheduleId, string changedByUserId)
    {
        var schedule = await _db.DoctorSchedules
            .Include(s => s.Doctor).ThenInclude(d => d.User)
            .Include(s => s.Appointments)
                .ThenInclude(a => a.Patient).ThenInclude(p => p.User)
            .FirstOrDefaultAsync(s => s.Id == scheduleId);

        if (schedule == null)
            return (false, "Schedule not found.", []);

        if (!schedule.IsAvailable)
            return (false, "Schedule is already marked unavailable.", []);

        // Collect active appointments for the staff summary
        var activeAppointments = schedule.Appointments
            .Where(a => a.Status != AppointmentStatus.Cancelled
                     && a.Status != AppointmentStatus.NoShow)
            .OrderBy(a => a.StartTime)
            .ToList();

        var activeAppointmentIds = activeAppointments.Select(a => a.Id).ToList();

        var affected = activeAppointments.Select(a => new AffectedAppointmentSummary(
            a.Id,
            a.AppointmentNumber,
            a.Patient?.User?.FullName ?? "Unknown",
            a.StartTime,
            a.Status
        )).ToList();

        // Mark unavailable and save — single SaveChanges, atomic
        schedule.IsAvailable = false;
        schedule.UpdatedAt   = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        // Raise ScheduleChanged AFTER commit only if patients are affected
        if (activeAppointmentIds.Any())
        {
            await _dispatcher.DispatchAsync(new ScheduleChangedEvent
            {
                ScheduleId             = scheduleId,
                DoctorName             = $"Dr. {schedule.Doctor.User.FullName}",
                ScheduleDate           = schedule.ScheduleDate,
                ChangedByUserId        = changedByUserId,
                ChangeReason           = "Doctor marked unavailable for this day.",
                AffectedAppointmentIds = activeAppointmentIds.AsReadOnly()
            });
        }

        return (true, null, affected);
    }

    // ── Schedule request / approve / decline / cancel ──────────────────────────

    public async Task<(bool Success, string? Error, DoctorSchedule? Schedule)>
        RequestScheduleAsync(int doctorProfileId, DateOnly date,
            TimeOnly startTime, TimeOnly endTime, int bufferMinutes,
            string? notes, string requestedByUserId, string requestedByName)
    {
        // ── Validation ───────────────────────────────────────────────────────

        if (endTime <= startTime)
            return (false, "End time must be after start time.", null);

        // Date must be today or later in clinic time.
        var clinicNow = _clock.ClinicNow();
        var today     = DateOnly.FromDateTime(clinicNow);
        if (date < today)
            return (false, "Schedule date cannot be in the past.", null);

        // If today, the start time must be now or later (same-day scheduling
        // is allowed; only genuinely past start times are rejected).
        if (date == today && startTime < TimeOnly.FromDateTime(clinicNow))
            return (false, "Start time must be now or later for a same-day schedule.", null);

        // In interval booking there are no fixed slots, so the only timing
        // requirement is: endTime > startTime (validated above).

        // No overlap with another Pending or Approved schedule for the same doctor on the same day.
        // The filtered unique index (ApprovalStatus <> 2) already allows Declined rows to coexist.
        // This service-level check gives a friendly error before hitting the DB constraint.
        var existing = await _db.DoctorSchedules
            .AnyAsync(s => s.DoctorProfileId == doctorProfileId
                        && s.ScheduleDate == date
                        && s.ApprovalStatus != ScheduleApprovalStatus.Declined);

        if (existing)
            return (false,
                $"A schedule already exists for this doctor on {date:dd MMM yyyy}. " +
                "Cancel the existing Pending request or wait for the admin to decline it first.", null);

        // ── Build the schedule (Pending, no pre-generated slots) ──────────────
        var schedule = new DoctorSchedule
        {
            DoctorProfileId    = doctorProfileId,
            ScheduleDate       = date,
            StartTime          = startTime,
            EndTime            = endTime,
            SlotDurationMinutes = 0,           // not used in interval booking
            BufferMinutes      = bufferMinutes,
            IsAvailable        = true,
            Notes              = notes,
            ApprovalStatus     = ScheduleApprovalStatus.Pending,
            RequestedByUserId  = requestedByUserId,
            CreatedAt          = DateTime.UtcNow
        };

        _db.DoctorSchedules.Add(schedule);
        await _db.SaveChangesAsync();

        // Dispatch ScheduleRequestedEvent AFTER successful save.
        var doctor = await _db.DoctorProfiles
            .Include(d => d.User)
            .FirstOrDefaultAsync(d => d.Id == doctorProfileId);

        await _dispatcher.DispatchAsync(new ScheduleRequestedEvent
        {
            ScheduleId      = schedule.Id,
            DoctorProfileId = doctorProfileId,
            DoctorName      = doctor != null ? $"Dr. {doctor.User.FullName}" : "Unknown",
            ScheduleDate    = date,
            RequestedByUserId = requestedByUserId,
            RequestedByName   = requestedByName
        });

        return (true, null, schedule);
    }

    public async Task<(bool Success, string? Error)> ApproveScheduleAsync(
        int scheduleId, string approvedByUserId, string approvedByName)
    {
        var schedule = await _db.DoctorSchedules
            .Include(s => s.Doctor).ThenInclude(d => d.User)
            .FirstOrDefaultAsync(s => s.Id == scheduleId);

        if (schedule == null) return (false, "Schedule not found.");
        if (schedule.ApprovalStatus != ScheduleApprovalStatus.Pending)
            return (false, "This schedule is no longer pending (it may have already been reviewed).");

        // Re-check: the schedule date/start time must not be in the past.
        // A request could have been submitted days ago and the admin is only now
        // approving — if the whole window has passed, the slots are useless.
        // A start time equal to "now" is still valid (same-day scheduling).
        var clinicNow = _clock.ClinicNow();
        var slotStart = schedule.ScheduleDate.ToDateTime(schedule.StartTime);
        if (slotStart < clinicNow)
            return (false,
                "This schedule's start time has already passed. " +
                "The request cannot be approved for a past date/time.");

        // ── Set Approved — interval booking has no pre-generated slots ─────────
        schedule.ApprovalStatus = ScheduleApprovalStatus.Approved;
        schedule.ReviewedByUserId = approvedByUserId;
        schedule.ReviewedAt      = DateTime.UtcNow;
        schedule.UpdatedAt       = DateTime.UtcNow;

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another admin approved or declined at the same moment.
            _db.ChangeTracker.Clear();
            return (false,
                "This schedule was just updated by another administrator. " +
                "Please refresh and try again.");
        }

        // Dispatch ScheduleApprovedEvent AFTER successful save.
        await _dispatcher.DispatchAsync(new ScheduleApprovedEvent
        {
            ScheduleId       = scheduleId,
            DoctorName       = $"Dr. {schedule.Doctor.User.FullName}",
            ScheduleDate     = schedule.ScheduleDate,
            SlotCount        = 0,   // interval booking: no pre-generated slots
            ApprovedByUserId = approvedByUserId,
            ApprovedByName   = approvedByName,
            RequestedByUserId = schedule.RequestedByUserId ?? ""
        });

        return (true, null);
    }

    public async Task<(bool Success, string? Error)> DeclineScheduleAsync(
        int scheduleId, string reason, string declinedByUserId, string declinedByName)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return (false, "A decline reason is required.");

        if (reason.Length > 500)
            return (false, "Decline reason must be 500 characters or fewer.");

        var schedule = await _db.DoctorSchedules
            .Include(s => s.Doctor).ThenInclude(d => d.User)
            .FirstOrDefaultAsync(s => s.Id == scheduleId);

        if (schedule == null) return (false, "Schedule not found.");
        if (schedule.ApprovalStatus != ScheduleApprovalStatus.Pending)
            return (false, "This schedule is no longer pending (it may have already been reviewed).");

        schedule.ApprovalStatus   = ScheduleApprovalStatus.Declined;
        schedule.DeclineReason    = reason;
        schedule.ReviewedByUserId = declinedByUserId;
        schedule.ReviewedAt       = DateTime.UtcNow;
        schedule.UpdatedAt        = DateTime.UtcNow;

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            return (false,
                "This schedule was just updated by another administrator. " +
                "Please refresh and try again.");
        }

        // Dispatch ScheduleDeclinedEvent AFTER successful save.
        await _dispatcher.DispatchAsync(new ScheduleDeclinedEvent
        {
            ScheduleId       = scheduleId,
            DoctorName       = $"Dr. {schedule.Doctor.User.FullName}",
            ScheduleDate     = schedule.ScheduleDate,
            DeclineReason    = reason,
            DeclinedByUserId  = declinedByUserId,
            DeclinedByName    = declinedByName,
            RequestedByUserId = schedule.RequestedByUserId ?? ""
        });

        return (true, null);
    }

    public async Task<(bool Success, string? Error)> CancelScheduleRequestAsync(
        int scheduleId, string requestedByUserId)
    {
        var schedule = await _db.DoctorSchedules.FirstOrDefaultAsync(s => s.Id == scheduleId);
        if (schedule == null) return (false, "Schedule not found.");

        // Only the requester can cancel their own Pending request.
        if (schedule.RequestedByUserId != requestedByUserId)
            return (false, "You can only cancel your own schedule requests.");

        if (schedule.ApprovalStatus != ScheduleApprovalStatus.Pending)
            return (false, "Only Pending schedule requests can be cancelled.");

        _db.DoctorSchedules.Remove(schedule);
        await _db.SaveChangesAsync();

        return (true, null);
    }

    public async Task<IList<DoctorSchedule>> GetPendingSchedulesAsync()
    {
        return await _db.DoctorSchedules
            .Include(s => s.Doctor).ThenInclude(d => d.User)
            .Include(s => s.Doctor).ThenInclude(d => d.Department)
            .Where(s => s.ApprovalStatus == ScheduleApprovalStatus.Pending)
            .OrderBy(s => s.ScheduleDate)
            .ToListAsync();
    }

    public async Task<int> GetPendingCountAsync()
    {
        return await _db.DoctorSchedules
            .CountAsync(s => s.ApprovalStatus == ScheduleApprovalStatus.Pending);
    }

    // ── Interval booking: available start times ────────────────────────────────

    public async Task<DoctorSchedule?> GetApprovedScheduleAsync(int doctorProfileId, DateOnly date)
    {
        return await _db.DoctorSchedules
            .Include(s => s.Doctor).ThenInclude(d => d.User)
            .Where(s => s.DoctorProfileId == doctorProfileId
                     && s.ScheduleDate == date
                     && s.IsAvailable
                     && (s.ApprovalStatus == ScheduleApprovalStatus.Approved
                      || s.ApprovalStatus == ScheduleApprovalStatus.AutoApproved)
                     && s.Doctor.IsActive)
            .FirstOrDefaultAsync();
    }

    public async Task<IList<AvailableStartTime>> GetAvailableStartTimesAsync(
        int doctorProfileId, DateOnly date, int serviceDurationMinutes)
    {
        var schedule = await GetApprovedScheduleAsync(doctorProfileId, date);
        if (schedule == null) return [];

        // Load active (non-cancelled, non-noshow) appointments on this schedule.
        var booked = await _db.Appointments
            .Where(a => a.DoctorScheduleId == schedule.Id
                     && a.Status != AppointmentStatus.Cancelled
                     && a.Status != AppointmentStatus.Rejected
                     && a.Status != AppointmentStatus.NoShow)
            .Select(a => new { a.StartTime, a.EndTime })
            .ToListAsync();

        var bookedIntervals = booked
            .Select(b => (Start: b.StartTime, End: b.EndTime))
            .OrderBy(b => b.Start)
            .ToList();

        // Clinic "now" in local time (UTC+3) so we skip start times that
        // have already passed. Only future start times are offered.
        var clinicNow     = _clock.ClinicNow();
        var scheduleDate  = schedule.ScheduleDate;
        var gridMinutes   = 5;
        var totalApptMinutes = serviceDurationMinutes + schedule.BufferMinutes;
        var results = new List<AvailableStartTime>();

        for (var t = schedule.StartTime;
             t.AddMinutes(totalApptMinutes) <= schedule.EndTime;
             t = t.AddMinutes(gridMinutes))
        {
            var apptStart     = t;
            var apptEnd       = t.AddMinutes(totalApptMinutes);
            var apptStartUtc  = scheduleDate.ToDateTime(apptStart); // local clinic time

            // Skip start times strictly in the past. A start time equal to
            // "now" is bookable (same-day scheduling). On a future date all
            // times pass; on today only now-and-later times pass.
            if (apptStartUtc < clinicNow)
                continue;

            // Skip start times that overlap a booked interval.
            // Intervals are [start, end) — start-inclusive, end-exclusive.
            var overlaps = bookedIntervals.Any(b =>
                apptStart < b.End && apptEnd > b.Start);

            if (!overlaps)
                results.Add(new AvailableStartTime(apptStart, apptEnd));
        }

        return results;
    }
}
