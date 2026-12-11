namespace ClinicAppointmentSystem.Models;

/// <summary>
/// Records one assignment of a triage case to a Triage Nurse.
/// Each assignment has its own lifecycle (Assigned → Accepted → ... → Released)
/// and is never overwritten — the full history of assignments per case is preserved
/// for audit and clinical-review purposes.
/// </summary>
public class NurseAssignment
{
    public int Id { get; set; }

    // ── Foreign keys ──────────────────────────────────────────────────────────

    /// <summary>The triage case this assignment belongs to.</summary>
    public int TriageCaseId { get; set; }
    public TriageCase TriageCase { get; set; } = null!;

    /// <summary>The nurse assigned to this case.</summary>
    public int NurseProfileId { get; set; }
    public NurseProfile Nurse { get; set; } = null!;

    // ── Assignment lifecycle ───────────────────────────────────────────────────

    public NurseAssignmentStatus Status { get; set; } = NurseAssignmentStatus.Assigned;

    // ── Audit ─────────────────────────────────────────────────────────────────

    /// <summary>UserId of the receptionist (or admin) who made the assignment.</summary>
    public string AssignedByUserId { get; set; } = string.Empty;

    /// <summary>When the assignment was created by the receptionist.</summary>
    public DateTime AssignedAt { get; set; } = DateTime.UtcNow;

    /// <summary>When the nurse accepted the assignment.</summary>
    public DateTime? AcceptedAt { get; set; }

    /// <summary>When the nurse completed the triage assessment.</summary>
    public DateTime? AssessmentCompletedAt { get; set; }

    /// <summary>When the assignment was released (completed, reassigned, or declined).</summary>
    public DateTime? ReleasedAt { get; set; }

    /// <summary>Reason for releasing the assignment (e.g. reassignment reason).</summary>
    public string? ReleaseReason { get; set; }

    // ── Handover ──────────────────────────────────────────────────────────────

    /// <summary>Notes recorded during shift handover for this assignment.</summary>
    public string? HandoverNotes { get; set; }

    /// <summary>The nurse this assignment was handed over to (if applicable).</summary>
    public int? HandoverToNurseProfileId { get; set; }

    // ── Concurrency ────────────────────────────────────────────────────────────

    /// <summary>RowVersion for race protection when two nurses try to accept the same assignment.</summary>
    [System.ComponentModel.DataAnnotations.Timestamp]
    public byte[]? RowVersion { get; set; }
}

/// <summary>
/// Lifecycle of a nurse assignment.
/// </summary>
public enum NurseAssignmentStatus
{
    /// <summary>Receptionist has assigned the case to the nurse; nurse has not yet accepted.</summary>
    Assigned            = 0,

    /// <summary>Nurse has accepted the assignment and is performing triage.</summary>
    Accepted            = 1,

    /// <summary>Nurse is actively recording the assessment.</summary>
    AssessmentInProgress = 2,

    /// <summary>Nurse has completed the assessment; the case moves to the doctor queue.</summary>
    AssessmentCompleted  = 3,

    /// <summary>Nurse declined the assignment (patient went back to the pool).</summary>
    Declined            = 4,

    /// <summary>Case was reassigned to a different nurse or moved on; assignment is no longer active.</summary>
    Released            = 5
}
