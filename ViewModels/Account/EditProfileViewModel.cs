using System.ComponentModel.DataAnnotations;

namespace ClinicAppointmentSystem.ViewModels.Account;

/// <summary>
/// Allows a patient to update their own personal and medical details.
/// Email and role are NOT editable here — admin-only operations.
/// </summary>
public class EditProfileViewModel
{
    // ── Personal info ─────────────────────────────────────────────────────────

    [Required, MaxLength(100)]
    [RegularExpression(InputPatterns.Name, ErrorMessage = InputPatterns.NameMessage)]
    [Display(Name = "First Name")]
    public string FirstName { get; set; } = string.Empty;

    [Required, MaxLength(100)]
    [RegularExpression(InputPatterns.Name, ErrorMessage = InputPatterns.NameMessage)]
    [Display(Name = "Middle Name")]
    public string? MiddleName { get; set; }

    [Required, MaxLength(100)]
    [RegularExpression(InputPatterns.Name, ErrorMessage = InputPatterns.NameMessage)]
    [Display(Name = "Last Name")]
    public string LastName { get; set; } = string.Empty;

    [PastDate]
    [DataType(DataType.Date)]
    [Display(Name = "Date of Birth")]
    public DateTime? DateOfBirth { get; set; }

    [MaxLength(20)]
    [Display(Name = "Gender")]
    public string? Gender { get; set; }

    [RegularExpression(InputPatterns.Phone, ErrorMessage = InputPatterns.PhoneMessage), MaxLength(30)]
    [Display(Name = "Phone Number")]
    public string? PhoneNumber { get; set; }

    // ── Address ───────────────────────────────────────────────────────────────

    [MaxLength(500)]
    [Display(Name = "Address")]
    public string? Address { get; set; }

    // ── Medical info (PatientProfile) ─────────────────────────────────────────

    [MaxLength(5)]
    [Display(Name = "Blood Type")]
    public string? BloodType { get; set; }

    [MaxLength(500)]
    [Display(Name = "Known Allergies")]
    public string? Allergies { get; set; }

    [MaxLength(500)]
    [Display(Name = "Chronic Conditions")]
    public string? ChronicConditions { get; set; }

    [MaxLength(500)]
    [Display(Name = "Current Medications")]
    public string? CurrentMedications { get; set; }

    [MaxLength(200)]
    [Display(Name = "Emergency Contact Name")]
    public string? EmergencyContactName { get; set; }

    [MaxLength(50)]
    [Display(Name = "Relationship")]
    public string? EmergencyContactRelationship { get; set; }

    [RegularExpression(InputPatterns.Phone, ErrorMessage = InputPatterns.PhoneMessage), MaxLength(20)]
    [Display(Name = "Emergency Contact Phone")]
    public string? EmergencyContactPhone { get; set; }
}
