using ClinicAppointmentSystem.Models;
using System.ComponentModel.DataAnnotations;

namespace ClinicAppointmentSystem.ViewModels.TriageNurse;

/// <summary>A patient/case awaiting nurse assignment, shown on the receptionist dashboard.</summary>
public class AwaitingNurseQueueItem
{
    public int CaseId { get; set; }
    public string CaseNumber { get; set; } = string.Empty;
    public string PatientName { get; set; } = string.Empty;
    public string? ChiefComplaint { get; set; }
    public DateTime ArrivedAt { get; set; }
    public TriageCaseStatus Status { get; set; }

    /// <summary>Currently assigned nurse name, if any (for reassignment display).</summary>
    public string? AssignedNurseName { get; set; }
    public int? AssignedNurseProfileId { get; set; }
}

/// <summary>A nurse shown in the receptionist assignment panel, with availability and workload.</summary>
public class NurseAssignmentPanelItem
{
    public int NurseProfileId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Specialization { get; set; }  // we reuse Bio or Department name
    public NurseAvailabilityStatus Availability { get; set; }
    public int ActiveCaseCount { get; set; }
    public int MaxConcurrentCases { get; set; }

    // ── Shift info ────────────────────────────────────────────────────────────

    /// <summary>True when the nurse has an active (started, not ended) shift.</summary>
    public bool IsOnShift { get; set; }

    /// <summary>Expected shift end time in clinic local time (null if not on shift).</summary>
    public DateTime? ShiftEndTime { get; set; }

    /// <summary>Shift start time in clinic local time (null if not on shift).</summary>
    public DateTime? ShiftStartTime { get; set; }

    /// <summary>True when the nurse can accept a new assignment (on shift, Available, under limit).</summary>
    public bool CanAssign =>
        IsOnShift
        && Availability == NurseAvailabilityStatus.Available
        && ActiveCaseCount < MaxConcurrentCases;

    /// <summary>Badge color for the availability badge.</summary>
    public string AvailabilityBadgeClass => Availability switch
    {
        NurseAvailabilityStatus.Available   => "bg-success",
        NurseAvailabilityStatus.Assigned   => "bg-primary",
        NurseAvailabilityStatus.Busy        => "bg-warning text-dark",
        NurseAvailabilityStatus.Unavailable => "bg-secondary",
        _ => "bg-light text-dark"
    };
}

/// <summary>Dashboard for the logged-in Triage Nurse.</summary>
public class NurseDashboardViewModel
{
    /// <summary>Cases assigned to this nurse that are awaiting acceptance.</summary>
    public IList<NurseCaseItem> AssignedToMe { get; set; } = new List<NurseCaseItem>();

    /// <summary>Cases this nurse is actively assessing.</summary>
    public IList<NurseCaseItem> InProgress { get; set; } = new List<NurseCaseItem>();

    /// <summary>
    /// Unassigned cases the nurse is permitted to pick up (awaiting nurse, no nurse assigned).
    /// A nurse can self-assign these if authorized.
    /// </summary>
    public IList<NurseCaseItem> UnassignedPool { get; set; } = new List<NurseCaseItem>();

    public NurseAvailabilityStatus MyAvailability { get; set; }
    public int NurseProfileId { get; set; }
    public int ActiveCaseCount { get; set; }
    public int MaxConcurrentCases { get; set; }

    // ── Shift info ────────────────────────────────────────────────────────────

    /// <summary>True when the nurse has an active shift.</summary>
    public bool IsOnShift { get; set; }

    /// <summary>Shift ID of the active shift (null if not on shift).</summary>
    public int? ActiveShiftId { get; set; }

    /// <summary>Expected shift start time (clinic local time).</summary>
    public DateTime? ShiftStartTime { get; set; }

    /// <summary>Expected shift end time (clinic local time).</summary>
    public DateTime? ShiftEndTime { get; set; }

    /// <summary>Actual shift start time (clinic local time).</summary>
    public DateTime? ActualStartTime { get; set; }

    /// <summary>Remaining shift duration (null if not on shift).</summary>
    public TimeSpan? RemainingShiftDuration { get; set; }

    /// <summary>Number of unread assignment notifications.</summary>
    public int UnreadAssignmentCount { get; set; }
}

/// <summary>A triage case shown on the nurse dashboard.</summary>
public class NurseCaseItem
{
    public int CaseId { get; set; }
    public string CaseNumber { get; set; } = string.Empty;
    public string PatientName { get; set; } = string.Empty;
    public string? ChiefComplaint { get; set; }
    public TriageCaseStatus Status { get; set; }
    public TriagePriority SuggestedPriority { get; set; }
    public TriagePriority AssignedPriority { get; set; }
    public DateTime ArrivedAt { get; set; }
    public DateTime? NurseAcceptedAt { get; set; }
    public int? AssignmentId { get; set; }

    public string PriorityBadgeClass => AssignedPriority switch
    {
        TriagePriority.Critical => "bg-danger",
        TriagePriority.Urgent   => "bg-warning text-dark",
        TriagePriority.Normal   => "bg-success",
        _ => "bg-secondary"
    };
}

/// <summary>Form for the nurse to submit a triage assessment.</summary>
public class TriageAssessmentViewModel
{
    public int CaseId { get; set; }
    public string CaseNumber { get; set; } = string.Empty;
    public string PatientName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Chief complaint is required.")]
    [StringLength(500, ErrorMessage = "Chief complaint must be 500 characters or fewer.")]
    public string ChiefComplaint { get; set; } = string.Empty;

    [Required(ErrorMessage = "Symptoms are required.")]
    [StringLength(2000, ErrorMessage = "Symptoms must be 2000 characters or fewer.")]
    public string Symptoms { get; set; } = string.Empty;

    [Range(30, 45, ErrorMessage = "Temperature must be between 30 and 45°C.")]
    public decimal? TemperatureCelsius { get; set; }

    [Range(20, 250, ErrorMessage = "Pulse must be between 20 and 250 bpm.")]
    public int? PulseRate { get; set; }

    [Range(40, 250, ErrorMessage = "Systolic BP must be between 40 and 250 mmHg.")]
    public int? BloodPressureSystolic { get; set; }

    [Range(20, 150, ErrorMessage = "Diastolic BP must be between 20 and 150 mmHg.")]
    public int? BloodPressureDiastolic { get; set; }

    [Range(5, 60, ErrorMessage = "Respiratory rate must be between 5 and 60.")]
    public int? RespiratoryRate { get; set; }

    [Range(50, 100, ErrorMessage = "SpO₂ must be between 50 and 100%.")]
    public int? OxygenSaturation { get; set; }

    [StringLength(2000, ErrorMessage = "Observations must be 2000 characters or fewer.")]
    public string? ClinicalObservations { get; set; }

    /// <summary>System-suggested priority (read-only, from vital rules).</summary>
    public TriagePriority SuggestedPriority { get; set; }

    /// <summary>The priority the nurse assigns or confirms.</summary>
    [Required(ErrorMessage = "Please assign a clinical priority.")]
    public TriagePriority AssignedPriority { get; set; }

    /// <summary>True when the nurse chose a different priority than the suggestion.</summary>
    public bool IsOverridden => AssignedPriority != SuggestedPriority;

    /// <summary>Mandatory when overriding the suggested priority.</summary>
    [StringLength(500, ErrorMessage = "Override reason must be 500 characters or fewer.")]
    public string? PriorityOverrideReason { get; set; }

    // ── Doctor assignment ──────────────────────────────────────────────────────

    /// <summary>
    /// Doctor the nurse assigns the patient to after assessment (optional).
    /// When set, the case is pre-assigned to this doctor in the doctor queue.
    /// When null, the case goes to the general doctor queue for any doctor to take.
    /// </summary>
    public int? SelectedDoctorProfileId { get; set; }
}

/// <summary>One doctor option shown in the nurse assessment form, grouped by department.</summary>
public class DoctorOptionForNurse
{
    public int DoctorProfileId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Specialization { get; set; } = string.Empty;
    public string DepartmentName { get; set; } = string.Empty;
    public int DepartmentId { get; set; }
}

/// <summary>Form for recording a reassessment (new vital reading).</summary>
public class TriageReassessmentViewModel
{
    public int CaseId { get; set; }

    [Range(30, 45)] public decimal? TemperatureCelsius { get; set; }
    [Range(20, 250)] public int? PulseRate { get; set; }
    [Range(40, 250)] public int? BloodPressureSystolic { get; set; }
    [Range(20, 150)] public int? BloodPressureDiastolic { get; set; }
    [Range(5, 60)] public int? RespiratoryRate { get; set; }
    [Range(50, 100)] public int? OxygenSaturation { get; set; }

    [StringLength(2000)] public string? ObservationNotes { get; set; }
}

/// <summary>View model for changing nurse availability.</summary>
public class UpdateAvailabilityViewModel
{
    public NurseAvailabilityStatus NewStatus { get; set; }
}

/// <summary>Form for starting a shift.</summary>
public class StartShiftViewModel
{
    /// <summary>Expected end time of the shift (start defaults to now).</summary>
    [Required(ErrorMessage = "Expected end time is required.")]
    [Display(Name = "Expected End Time")]
    public DateTime ExpectedEndTime { get; set; }
}

/// <summary>Form for ending a shift with handover.</summary>
public class EndShiftViewModel
{
    public int ShiftId { get; set; }

    /// <summary>Number of unfinished assignments at shift end.</summary>
    public int UnfinishedAssignmentCount { get; set; }

    /// <summary>
    /// Handover notes — mandatory if there are unfinished assignments.
    /// </summary>
    [Display(Name = "Handover Notes")]
    [StringLength(2000, ErrorMessage = "Handover notes must be 2000 characters or fewer.")]
    public string? HandoverNotes { get; set; }

    /// <summary>Nurse to hand over unfinished assignments to (optional).</summary>
    [Display(Name = "Hand Over To")]
    public int? HandoverToNurseProfileId { get; set; }

    /// <summary>List of available nurses for the handover dropdown.</summary>
    public IList<NurseAssignmentPanelItem> AvailableNursesForHandover { get; set; } = new List<NurseAssignmentPanelItem>();
}
