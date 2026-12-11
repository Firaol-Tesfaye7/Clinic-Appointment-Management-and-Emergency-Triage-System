using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace ClinicAppointmentSystem.ViewModels.Triage;

/// <summary>
/// Form for submitting a new triage case.
/// Used by Receptionists and Doctors.
/// </summary>
public class TriageSubmitViewModel
{
    // ── Patient selection: either pick an existing patient OR enter walk-in details ─

    [Display(Name = "Registered Patient")]
    public int? PatientProfileId { get; set; }
    public IEnumerable<SelectListItem> PatientList { get; set; } = [];

    [Display(Name = "Walk-in? (no registered patient)")]
    public bool IsWalkIn { get; set; }

    [StringLength(200)] [Display(Name = "Walk-in Name")]
    public string? WalkInName { get; set; }

    [Range(0, 150)] [Display(Name = "Walk-in Age")]
    public int? WalkInAge { get; set; }

    [StringLength(20)] [Display(Name = "Walk-in Gender")]
    public string? WalkInGender { get; set; }

    // ── Clinical info ──────────────────────────────────────────────────────────

    [Required] [StringLength(500)]
    [Display(Name = "Chief Complaint")]
    public string ChiefComplaint { get; set; } = string.Empty;

    [Required] [StringLength(2000)]
    [Display(Name = "Symptoms / Description")]
    public string Symptoms { get; set; } = string.Empty;

    // ── Vital signs ────────────────────────────────────────────────────────────

    [Range(25.0, 45.0)] [Display(Name = "Temperature (C)")]
    public decimal? TemperatureCelsius { get; set; }

    [Range(20, 220)] [Display(Name = "Pulse (bpm)")]
    public int? PulseRate { get; set; }

    [Range(40, 250)] [Display(Name = "Systolic BP (mmHg)")]
    public int? BloodPressureSystolic { get; set; }

    [Range(20, 200)] [Display(Name = "Diastolic BP (mmHg)")]
    public int? BloodPressureDiastolic { get; set; }

    [Range(4, 60)] [Display(Name = "Respiratory Rate (per min)")]
    public int? RespiratoryRate { get; set; }

    [Range(50, 100)] [Display(Name = "Oxygen Saturation (%)")]
    public int? OxygenSaturation { get; set; }

    // ── Arrival time (defaults to now) ──────────────────────────────────────────

    [Display(Name = "Arrival Time")]
    [DataType(DataType.DateTime)]
    public DateTime ArrivedAt { get; set; } = DateTime.UtcNow;

    // ── Priority (server recomputes suggestion; staff may override) ────────────

    [Required] [Display(Name = "Assigned Priority")]
    public TriagePriority_ViewModel AssignedPriority { get; set; } = TriagePriority_ViewModel.Normal;

    [Display(Name = "Override Reason (required if different from suggestion)")]
    [StringLength(500)]
    public string? OverrideReason { get; set; }

    /// <summary>
    /// Front-desk (non-clinical) escalation: the receptionist sees a possible emergency and flags it so a clinician
    /// is alerted immediately. Escalate-only; it is not a clinical classification. Ignored for doctors.
    /// </summary>
    [Display(Name = "Possible emergency - alert a clinician immediately")]
    public bool FrontDeskRedFlag { get; set; }
}

/// <summary>Enum mirror for the view so we get display names.</summary>
public enum TriagePriority_ViewModel
{
    Critical = 1,
    Urgent   = 2,
    Normal   = 3
}
