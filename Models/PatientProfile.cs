namespace ClinicAppointmentSystem.Models;

/// <summary>
/// Medical and personal details specific to a patient.
/// Linked 1-to-1 with ApplicationUser (role = "Patient").
/// </summary>
public class PatientProfile
{
    public int Id { get; set; }

    /// <summary>Human-readable unique patient ID, e.g. PT-2026-000123 (generated from a DB sequence).</summary>
    [System.ComponentModel.DataAnnotations.StringLength(20)]
    public string? PatientNumber { get; set; }

    // ── Medical info ──────────────────────────────────────────────────────────

    /// <summary>A / B / AB / O.</summary>
    public string? BloodType { get; set; }

    /// <summary>Known allergies – free text, kept short.</summary>
    public string? Allergies { get; set; }

    /// <summary>Chronic conditions, comma-separated or free text.</summary>
    public string? ChronicConditions { get; set; }

    /// <summary>Current medications the patient is taking.</summary>
    public string? CurrentMedications { get; set; }

    /// <summary>Emergency contact full name.</summary>
    public string? EmergencyContactName { get; set; }

    /// <summary>Relationship to the emergency contact (Parent, Spouse, Sibling, Other).</summary>
    public string? EmergencyContactRelationship { get; set; }

    /// <summary>Emergency contact phone number.</summary>
    public string? EmergencyContactPhone { get; set; }

    /// <summary>Home address.</summary>
    public string? Address { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    // ── Foreign key ───────────────────────────────────────────────────────────

    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;

    // ── Navigation ────────────────────────────────────────────────────────────

    /// <summary>All appointments this patient has ever booked.</summary>
    public ICollection<Appointment> Appointments { get; set; } = new List<Appointment>();

    /// <summary>Any triage cases submitted for this patient.</summary>
    public ICollection<TriageCase> TriageCases { get; set; } = new List<TriageCase>();
}
