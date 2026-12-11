using System.ComponentModel.DataAnnotations;
using ClinicAppointmentSystem.Models;

namespace ClinicAppointmentSystem.ViewModels.Triage;

/// <summary>
/// Full detail view of one triage case.
/// Also serves as the form for the doctor's status update and priority change.
/// </summary>
public class TriageCaseDetailsViewModel
{
    public int Id { get; set; }
    public string CaseNumber { get; set; } = string.Empty;

    // Patient info
    public string PatientName { get; set; } = string.Empty;
    public int? WalkInAge { get; set; }
    public string? WalkInGender { get; set; }
    public bool IsWalkIn { get; set; }

    // Clinical
    public string ChiefComplaint { get; set; } = string.Empty;
    public string Symptoms { get; set; } = string.Empty;

    // Vitals
    public decimal? TemperatureCelsius { get; set; }
    public int? PulseRate { get; set; }
    public int? BloodPressureSystolic { get; set; }
    public int? BloodPressureDiastolic { get; set; }
    public int? RespiratoryRate { get; set; }
    public int? OxygenSaturation { get; set; }

    // Priority
    public TriagePriority SuggestedPriority { get; set; }
    public TriagePriority AssignedPriority { get; set; }
    public bool IsOverridden { get; set; }
    public string? PriorityOverrideReason { get; set; }
    public string SuggestionExplanation { get; set; } = string.Empty;

    // Status
    public TriageCaseStatus Status { get; set; }
    public DateTime ArrivedAt { get; set; }
    public DateTime? AttendedAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public DateTime CreatedAt { get; set; }

    // Doctor
    public string? AssignedDoctorName { get; set; }
    public int? AssignedDoctorProfileId { get; set; }

    // Nurse assessment
    public string? AssignedNurseName { get; set; }
    public DateTime? AssessmentCompletedAt { get; set; }

    // Staff info
    public string SubmittedByName { get; set; } = string.Empty;

    // ── Editable fields for status update (doctor) ────────────────────────────

    [Display(Name = "New Status")]
    public TriageCaseStatus? NewStatus { get; set; }

    // ── Editable fields for priority change (doctor/receptionist) ──────────────

    [Display(Name = "New Priority")]
    public TriagePriority? NewPriority { get; set; }

    [Display(Name = "Reason (required)")]
    [StringLength(500)]
    public string? ChangePriorityReason { get; set; }

    // ── Option A: vital history, treatment notes, reassignment ────────────────

    public IList<ClinicAppointmentSystem.Models.TriageVitalReading> VitalHistory { get; set; } = [];
    public string? TreatmentNotes    { get; set; }
    public string? NewTreatmentNotes { get; set; }
    public IList<DoctorOptionItem>   AvailableDoctors { get; set; } = [];
}

/// <summary>Lightweight doctor option for the reassignment dropdown.</summary>
public class DoctorOptionItem
{
    public int    ProfileId { get; set; }
    public string FullName  { get; set; } = string.Empty;
}
