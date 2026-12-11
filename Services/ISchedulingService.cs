using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.ViewModels.Scheduling;

namespace ClinicAppointmentSystem.Services;

/// <summary>Summary of one appointment affected by a schedule change.</summary>
public record AffectedAppointmentSummary(
    int AppointmentId,
    string AppointmentNumber,
    string PatientName,
    TimeOnly StartTime,
    AppointmentStatus Status
);

/// <summary>
/// Manages doctor schedules and the time slots generated from them.
/// Controllers call this instead of touching the DbContext directly.
/// </summary>
public interface ISchedulingService
{
    // ── Schedules ─────────────────────────────────────────────────────────────

    /// <summary>Returns all schedules with doctor info, ordered by date desc.</summary>
    Task<IList<DoctorSchedule>> GetAllSchedulesAsync();

    /// <summary>Returns all schedules for a specific doctor.</summary>
    Task<IList<DoctorSchedule>> GetSchedulesByDoctorAsync(int doctorProfileId);

    /// <summary>Returns future schedules for a doctor (for the patient slot-picker).
    /// Only Approved + Available schedules are returned.</summary>
    Task<IList<DoctorSchedule>> GetUpcomingSchedulesForDoctorAsync(int doctorProfileId);

    /// <summary>Gets one schedule by id, including its time slots.</summary>
    Task<DoctorSchedule?> GetScheduleByIdAsync(int scheduleId);

    /// <summary>
    /// Creates a DoctorSchedule with ApprovalStatus = AutoApproved and generates
    /// all time slots. Used by admin direct-create only.
    /// Returns (success, errorMessage, created schedule).
    /// </summary>
    Task<(bool Success, string? Error, DoctorSchedule? Schedule)>
        CreateScheduleWithSlotsAsync(CreateScheduleViewModel vm);

    /// <summary>
    /// Submits a schedule request (ApprovalStatus = Pending, NO time slots).
    /// Used by doctors and receptionists.
    /// </summary>
    Task<(bool Success, string? Error, DoctorSchedule? Schedule)>
        RequestScheduleAsync(int doctorProfileId, DateOnly date,
            TimeOnly startTime, TimeOnly endTime, int bufferMinutes,
            string? notes, string requestedByUserId, string requestedByName);

    /// <summary>
    /// Approves a Pending schedule: generates time slots, sets Approved.
    /// Uses RowVersion for concurrency — returns friendly error on conflict.
    /// </summary>
    Task<(bool Success, string? Error)> ApproveScheduleAsync(
        int scheduleId, string approvedByUserId, string approvedByName);

    /// <summary>
    /// Declines a Pending schedule: sets Declined with a reason.
    /// Uses RowVersion for concurrency — returns friendly error on conflict.
    /// </summary>
    Task<(bool Success, string? Error)> DeclineScheduleAsync(
        int scheduleId, string reason, string declinedByUserId, string declinedByName);

    /// <summary>
    /// Cancels a Pending schedule request (the requester can cancel their own).
    /// Only Pending schedules can be cancelled.
    /// </summary>
    Task<(bool Success, string? Error)> CancelScheduleRequestAsync(
        int scheduleId, string requestedByUserId);

    /// <summary>Returns all Pending schedule requests (for admin review).</summary>
    Task<IList<DoctorSchedule>> GetPendingSchedulesAsync();

    /// <summary>Returns the count of Pending schedule requests (for badge).</summary>
    Task<int> GetPendingCountAsync();

    /// <summary>
    /// Deletes a schedule.  If any active appointments occupy its slots,
    /// the delete is blocked and a list of affected appointment numbers is returned.
    /// </summary>
    Task<(bool Success, string? Error, IList<string> AffectedAppointments)>
        DeleteScheduleAsync(int scheduleId);

    /// <summary>
    /// Marks a schedule as unavailable (doctor called in sick, etc.).
    /// If active appointments exist, raises ScheduleChanged so patients are notified
    /// and appointments are flagged. This is a REAL schedule change, unlike a blocked delete.
    /// Returns the list of affected appointment summaries so staff can see who is impacted.
    /// </summary>
    Task<(bool Success, string? Error, IList<AffectedAppointmentSummary> Affected)>
        MarkUnavailableAsync(int scheduleId, string changedByUserId);

    // ── Time slot queries (interval booking) ─────────────────────────────────

    /// <summary>
    /// Returns valid start times for a new appointment on a given date.
    /// A start time is offered only if the whole appointment (start to start+duration)
    /// fits within a free interval of the schedule. Start times are on a configurable
    /// grid (e.g. every 5 minutes).
    /// </summary>
    Task<IList<AvailableStartTime>> GetAvailableStartTimesAsync(
        int doctorProfileId, DateOnly date, int serviceDurationMinutes);

    /// <summary>
    /// Returns the approved schedule for a doctor on a given date, or null.
    /// </summary>
    Task<DoctorSchedule?> GetApprovedScheduleAsync(int doctorProfileId, DateOnly date);
}

/// <summary>
/// One valid start time for a new appointment, with the computed end time.
/// </summary>
public record AvailableStartTime(TimeOnly StartTime, TimeOnly EndTime);
