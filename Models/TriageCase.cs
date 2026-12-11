namespace ClinicAppointmentSystem.Models;

/// <summary>
/// An emergency triage submission. Supports both registered patients and walk-ins.
/// Queue ordering: AssignedPriority ASC (1=Critical first), then ArrivedAt ASC.
///
/// Priority scale is inspired by ESI / Manchester triage. Suggested priority is decision support only; the final classification
/// is made and owned by the responsible clinician (nurse / doctor).
/// </summary>
public class TriageCase
{
    public int Id { get; set; }

    /// <summary>Unique reference, e.g. "TRG-20261101093524-A3F2B1".</summary>
    public string CaseNumber { get; set; } = string.Empty;

    // ── Walk-in support ────────────────────────────────────────────────────────
    // Simplest design: if PatientProfileId is null, it's a walk-in.
    // Store name/age/gender directly on the case. No separate entity needed.
    // Justification: walk-ins are transient — they may not have a full profile,
    // and creating an ApplicationUser + PatientProfile for every walk-in is overkill.

    /// <summary>Nullable: null for walk-ins, set for registered patients.</summary>
    public int? PatientProfileId { get; set; }
    public PatientProfile? Patient { get; set; }

    /// <summary>Used when PatientProfileId is null (walk-in).</summary>
    public string? WalkInName   { get; set; }
    public int?    WalkInAge     { get; set; }
    public string? WalkInGender { get; set; }

    /// <summary>Computed display name: registered patient name or walk-in name.</summary>
    public string DisplayName => Patient?.User?.FullName ?? WalkInName ?? "Unknown";

    // ── Symptoms & vitals ─────────────────────────────────────────────────────

    /// <summary>Short chief complaint, e.g. "Chest pain" or "Difficulty breathing".</summary>
    public string ChiefComplaint { get; set; } = string.Empty;

    /// <summary>Longer free-text description of symptoms.</summary>
    public string Symptoms { get; set; } = string.Empty;

    /// <summary>Body temperature in C.</summary>
    public decimal? TemperatureCelsius { get; set; }

    /// <summary>Heart rate in beats per minute.</summary>
    public int? PulseRate { get; set; }

    /// <summary>Systolic blood pressure in mmHg.</summary>
    public int? BloodPressureSystolic { get; set; }

    /// <summary>Diastolic blood pressure in mmHg.</summary>
    public int? BloodPressureDiastolic { get; set; }

    /// <summary>Respiratory rate in breaths per minute.</summary>
    public int? RespiratoryRate { get; set; }

    /// <summary>Peripheral oxygen saturation in % (SpO2).</summary>
    public int? OxygenSaturation { get; set; }

    // ── Priority ──────────────────────────────────────────────────────────────

    /// <summary>System-suggested priority derived from vitals rules (server-computed).</summary>
    public TriagePriority SuggestedPriority { get; set; } = TriagePriority.Normal;

    /// <summary>Final priority set by staff (may override suggestion).</summary>
    public TriagePriority AssignedPriority { get; set; } = TriagePriority.Normal;

    /// <summary>True when staff chose a different priority than the suggestion.</summary>
    public bool IsOverridden { get; set; } = false;

    /// <summary>Mandatory reason when staff overrides the suggested priority.</summary>
    public string? PriorityOverrideReason { get; set; }

    // ── Status & timing ───────────────────────────────────────────────────────

    public TriageCaseStatus Status { get; set; } = TriageCaseStatus.Waiting;

    /// <summary>When the patient physically arrived (used for queue tie-breaking).</summary>
    public DateTime ArrivedAt { get; set; } = DateTime.UtcNow;

    /// <summary>When a doctor started treating this patient.</summary>
    public DateTime? AttendedAt { get; set; }

    /// <summary>When the case was closed.</summary>
    public DateTime? ClosedAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    // ── Concurrency token (for "Take case" race protection) ───────────────────
    [System.ComponentModel.DataAnnotations.Timestamp]
    public byte[]? RowVersion { get; set; }

    // ── Foreign keys ──────────────────────────────────────────────────────────

    /// <summary>Receptionist or doctor who submitted this case.</summary>
    public string SubmittedByUserId { get; set; } = string.Empty;

    /// <summary>Doctor assigned to handle this triage case (null until taken).</summary>
    public int? AssignedDoctorProfileId { get; set; }
    public DoctorProfile? AssignedDoctor { get; set; }

    // ── Triage Nurse assignment ───────────────────────────────────────────────

    /// <summary>Currently assigned triage nurse (null until a receptionist assigns one).</summary>
    public int? AssignedNurseProfileId { get; set; }
    public NurseProfile? AssignedNurse { get; set; }

    /// <summary>When the nurse accepted the assignment.</summary>
    public DateTime? NurseAcceptedAt { get; set; }

    /// <summary>When the nurse completed the triage assessment (case moves to doctor queue).</summary>
    public DateTime? AssessmentCompletedAt { get; set; }

    /// <summary>All nurse-assignment records for this case (history of assignments).</summary>
    public ICollection<NurseAssignment> NurseAssignments { get; set; } = new List<NurseAssignment>();

    // ── Option A additions ────────────────────────────────────────────────────

    /// <summary>
    /// Treatment observations recorded by the assigned doctor during treatment.
    /// Editable only by the assigned doctor while the case is InTreatment.
    /// </summary>
    public string? TreatmentNotes { get; set; }

    /// <summary>Mandatory reason when the case is reassigned to a different doctor.</summary>
    public string? ReassignedReason { get; set; }

    /// <summary>UserId of the staff member who performed the most recent reassignment.</summary>
    public string? ReassignedByUserId { get; set; }

    /// <summary>All vital-sign readings for this case (first at submission, others at reassessment).</summary>
    public ICollection<TriageVitalReading> VitalReadings { get; set; } = new List<TriageVitalReading>();
}

/// <summary>
/// Simplified three-level priority scale (explicit values).
/// 1 = Critical (life-threatening), 2 = Urgent, 3 = Normal.
/// </summary>
public enum TriagePriority
{
    Critical = 1,
    Urgent   = 2,
    Normal   = 3
}

/// <summary>
/// Lifecycle of a triage case (explicit values).
///
/// Nurse workflow adds three stages before Waiting:
///   AwaitingNurse  → receptionist registered, waiting for nurse assignment.
///   WithNurse       → nurse accepted and is performing the assessment.
///   AwaitingDoctor  → nurse completed assessment, case is in the doctor queue.
/// Existing statuses (Waiting, InTreatment, Completed, LeftWithoutBeingSeen)
/// are preserved unchanged. Waiting is used by the legacy direct-submission
/// path and by cases that skip nurse triage.
/// </summary>
public enum TriageCaseStatus
{
    AwaitingNurse       = 10, // registered patient, waiting for nurse assignment
    WithNurse            = 11, // nurse is performing the triage assessment
    AwaitingDoctor       = 12, // nurse completed assessment, in doctor queue
    Waiting              = 0,  // in queue, not yet seen (legacy / direct submission)
    InTreatment          = 1,  // doctor is currently treating
    Completed            = 2,  // discharged / resolved
    LeftWithoutBeingSeen = 3   // patient left before being seen
}
