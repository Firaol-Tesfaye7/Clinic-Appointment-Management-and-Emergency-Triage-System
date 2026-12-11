namespace ClinicAppointmentSystem.Models;

/// <summary>
/// Profile for a Triage Nurse user.
/// Every ApplicationUser in the "TriageNurse" role has exactly one NurseProfile.
/// Linked 1-to-1 with ApplicationUser, analogous to DoctorProfile.
/// </summary>
public class NurseProfile
{
    public int Id { get; set; }

    // ── Qualifications ────────────────────────────────────────────────────────

    /// <summary>Professional nursing licence / registration number.</summary>
    public string? LicenseNumber { get; set; }

    /// <summary>Clinical department the nurse is primarily assigned to (optional).</summary>
    public int? DepartmentId { get; set; }
    public Department? Department { get; set; }

    /// <summary>Years of clinical experience.</summary>
    public int YearsOfExperience { get; set; }

    /// <summary>Short professional bio shown in the assignment panel.</summary>
    public string? Bio { get; set; }

    // ── Availability ──────────────────────────────────────────────────────────

    /// <summary>
    /// Current operational availability of the nurse.
    /// Changed by the nurse themselves or by an Admin.
    /// Receptionist uses this when deciding who to assign.
    /// </summary>
    public NurseAvailabilityStatus Availability { get; set; } = NurseAvailabilityStatus.Available;

    /// <summary>Maximum number of simultaneous active cases allowed for this nurse.</summary>
    public int MaxConcurrentCases { get; set; } = 3;

    // ── Soft delete ───────────────────────────────────────────────────────────

    public bool IsActive { get; set; } = true;

    /// <summary>Concurrency token: serialises concurrent assignments to the same nurse.</summary>
    [System.ComponentModel.DataAnnotations.Timestamp]
    public byte[]? RowVersion { get; set; }

    // ── Timestamps ────────────────────────────────────────────────────────────

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    // ── Foreign key ───────────────────────────────────────────────────────────

    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;

    // ── Navigation ────────────────────────────────────────────────────────────

    /// <summary>All nurse-assignment records where this nurse was assigned.</summary>
    public ICollection<NurseAssignment> Assignments { get; set; } = new List<NurseAssignment>();

    /// <summary>All shift records for this nurse (history of shifts).</summary>
    public ICollection<NurseShift> Shifts { get; set; } = new List<NurseShift>();

    // ── Computed helpers ──────────────────────────────────────────────────────

    /// <summary>Number of triage cases currently actively assigned to this nurse.</summary>
    public int ActiveCaseCount =>
        Assignments.Count(a => a.Status == NurseAssignmentStatus.Accepted
                             || a.Status == NurseAssignmentStatus.AssessmentInProgress);
}

/// <summary>
/// Operational availability of a Triage Nurse.
/// Set by the nurse (or admin). Does NOT correspond to login state.
/// Requires an active shift for Available or Assigned states.
/// </summary>
public enum NurseAvailabilityStatus
{
    /// <summary>On duty with an active shift, ready to receive a patient.</summary>
    Available   = 0,

    /// <summary>Currently occupied with triage or handling a patient.</summary>
    Busy        = 1,

    /// <summary>Off duty, on break, or not accepting assignments.</summary>
    Unavailable = 2,

    /// <summary>A patient has been assigned but not yet accepted by the nurse.</summary>
    Assigned    = 3
}
