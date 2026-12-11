namespace ClinicAppointmentSystem.Models;

/// <summary>
/// Records one working shift for a Triage Nurse.
/// A nurse must have an Active shift to appear as Available to receptionists.
/// Shifts are never overwritten — the full history is preserved for audit.
/// </summary>
public class NurseShift
{
    public int Id { get; set; }

    // ── Foreign key ───────────────────────────────────────────────────────────

    public int NurseProfileId { get; set; }
    public NurseProfile Nurse { get; set; } = null!;

    // ── Shift timing (all UTC in DB, displayed in clinic local time) ──────────

    /// <summary>When the nurse expects to start (set by the nurse at confirmation).</summary>
    public DateTime ExpectedStartTime { get; set; }

    /// <summary>When the nurse expects the shift to end (set by the nurse at confirmation).</summary>
    public DateTime ExpectedEndTime { get; set; }

    /// <summary>Actual server-recorded start timestamp (when the nurse confirmed/started).</summary>
    public DateTime? ActualStartTime { get; set; }

    /// <summary>Actual server-recorded end timestamp (when the nurse ended the shift).</summary>
    public DateTime? ActualEndTime { get; set; }

    // ── Lifecycle ─────────────────────────────────────────────────────────────

    public NurseShiftStatus Status { get; set; } = NurseShiftStatus.Scheduled;

    /// <summary>
    /// True when the nurse explicitly confirmed the shift (as opposed to just
    /// having it scheduled). A shift must be confirmed before it becomes Active.
    /// </summary>
    public bool IsConfirmed { get; set; }

    // ── Handover ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Notes recorded by the nurse when ending the shift.
    /// Mandatory when the nurse has unfinished assignments.
    /// </summary>
    public string? HandoverNotes { get; set; }

    /// <summary>Nurse the active assignments were handed over to (optional).</summary>
    public int? HandoverToNurseProfileId { get; set; }

    // ── Concurrency ────────────────────────────────────────────────────────────

    [System.ComponentModel.DataAnnotations.Timestamp]
    public byte[]? RowVersion { get; set; }

    // ── Timestamps ────────────────────────────────────────────────────────────

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    // ── Computed helpers ───────────────────────────────────────────────────────

    /// <summary>True if the shift is currently active and within its expected time window.</summary>
    public bool IsActive => Status == NurseShiftStatus.Active && ActualEndTime == null;

    /// <summary>Remaining duration based on expected end time (may be negative if overdue).</summary>
    public TimeSpan RemainingDuration =>
        ExpectedEndTime - DateTime.UtcNow;
}

/// <summary>
/// Lifecycle of a nurse shift.
/// </summary>
public enum NurseShiftStatus
{
    /// <summary>Shift has been scheduled but not yet confirmed/started by the nurse.</summary>
    Scheduled = 0,

    /// <summary>Nurse has confirmed and started the shift — they are on duty.</summary>
    Active    = 1,

    /// <summary>Nurse has ended the shift — they are off duty.</summary>
    Ended     = 2,

    /// <summary>Shift was cancelled before it started.</summary>
    Cancelled = 3
}
