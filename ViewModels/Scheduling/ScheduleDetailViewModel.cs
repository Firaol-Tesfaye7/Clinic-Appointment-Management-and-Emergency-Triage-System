using ClinicAppointmentSystem.Models;

namespace ClinicAppointmentSystem.ViewModels.Scheduling;

/// <summary>
/// Read-only view of one schedule day with its appointment intervals.
/// Used on the admin/receptionist/doctor detail page.
/// </summary>
public class ScheduleDetailViewModel
{
    public int ScheduleId { get; set; }
    public string DoctorName { get; set; } = string.Empty;
    public string Specialization { get; set; } = string.Empty;
    public DateOnly ScheduleDate { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public int SlotDurationMinutes { get; set; }
    public int BufferMinutes { get; set; }
    public string? Notes { get; set; }
    public bool IsAvailable { get; set; } = true;
    public ScheduleApprovalStatus ApprovalStatus { get; set; }
    public string? RequestedByUserId { get; set; }
    public string? DeclineReason { get; set; }
    public bool CanReview { get; set; }
    public bool CanCancel { get; set; }

    /// <summary>Time intervals for the day timeline (booked + free).</summary>
    public IList<IntervalViewModel> Intervals { get; set; } = [];
}

/// <summary>
/// One interval in the day timeline.
/// </summary>
public class IntervalViewModel
{
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }

    /// <summary>"green" (free future), "red" (booked), "blue" (free past), "grey" (unavailable).</summary>
    public string Color { get; set; } = "grey";

    /// <summary>Text label for accessibility.</summary>
    public string Label { get; set; } = "Unavailable";

    /// <summary>Patient name for booked intervals (admin only).</summary>
    public string? PatientName { get; set; }

    /// <summary>Appointment id for linking.</summary>
    public int? AppointmentId { get; set; }

    /// <summary>Appointment number for tooltip.</summary>
    public string? AppointmentNumber { get; set; }

    /// <summary>Appointment status for admin display.</summary>
    public AppointmentStatus? AppointmentStatus { get; set; }
}
