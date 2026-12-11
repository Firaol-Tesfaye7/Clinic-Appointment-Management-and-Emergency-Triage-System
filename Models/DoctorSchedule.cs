namespace ClinicAppointmentSystem.Models;

/// <summary>
/// Represents one working day for a doctor: the date, start/end times,
/// and the maximum number of appointments allowed that day.
/// Time slots are generated from this when approved.
/// </summary>
public class DoctorSchedule
{
    public int Id { get; set; }

    /// <summary>The calendar date this schedule covers.</summary>
    public DateOnly ScheduleDate { get; set; }

    /// <summary>When the doctor starts accepting patients that day.</summary>
    public TimeOnly StartTime { get; set; }

    /// <summary>When the doctor finishes that day.</summary>
    public TimeOnly EndTime { get; set; }

    /// <summary>Duration of each appointment slot in minutes.</summary>
    public int SlotDurationMinutes { get; set; } = 30;

    /// <summary>
    /// Optional buffer minutes added after each appointment's service duration.
    /// EndTime = StartTime + service.DurationMinutes + BufferMinutes.
    /// Default 0 (no buffer).
    /// </summary>
    public int BufferMinutes { get; set; } = 0;

    /// <summary>False means the doctor is unavailable (holiday, etc.).</summary>
    public bool IsAvailable { get; set; } = true;

    public string? Notes { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    // ── Concurrency token ─────────────────────────────────────────────────────
    [System.ComponentModel.DataAnnotations.Timestamp]
    public byte[]? RowVersion { get; set; }

    // ── Phase 8: Schedule approval workflow ────────────────────────────────────

    /// <summary>
    /// Approval status: Pending (requested by doctor/receptionist, awaiting admin),
    /// Approved (admin approved, slots generated and bookable),
    /// Declined (admin declined with a reason, no slots).
    /// Admin direct-create is AutoApproved (treated as Approved).
    /// </summary>
    public ScheduleApprovalStatus ApprovalStatus { get; set; }
        = ScheduleApprovalStatus.Approved;

    /// <summary>UserId of the person who requested the schedule (doctor or receptionist).</summary>
    public string? RequestedByUserId { get; set; }

    /// <summary>UserId of the admin who approved or declined. Null until reviewed.</summary>
    public string? ReviewedByUserId { get; set; }

    /// <summary>Required when Declined. Null otherwise.</summary>
    public string? DeclineReason { get; set; }

    /// <summary>When the admin approved or declined.</summary>
    public DateTime? ReviewedAt { get; set; }

    // ── Foreign key ───────────────────────────────────────────────────────────

    public int DoctorProfileId { get; set; }
    public DoctorProfile Doctor { get; set; } = null!;

    // ── Navigation ────────────────────────────────────────────────────────────

    /// <summary>Appointments booked within this schedule's availability window.</summary>
    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();
}

/// <summary>
/// Approval lifecycle for a DoctorSchedule.
/// Explicit numeric values match the SQL Server filtered index filter:
///   [ApprovalStatus] &lt;&gt; 2  (excludes Declined only)
/// </summary>
public enum ScheduleApprovalStatus
{
    Pending      = 0,
    Approved     = 1,
    Declined     = 2,
    AutoApproved = 3
}
