using System.ComponentModel.DataAnnotations;
using ClinicAppointmentSystem.ViewModels.Account;

namespace ClinicAppointmentSystem.ViewModels.Receptionist;

/// <summary>
/// Used by a Receptionist to register a new patient account.
/// A temporary password is generated server-side and shown once after registration.
/// The patient account is created with EmailConfirmed = true (no verification needed
/// since the receptionist created it in person).
/// </summary>
public class RegisterPatientViewModel
{
    // ── Personal Information ───────────────────────────────────────────────────

    [Required, MaxLength(100)]
    [RegularExpression(InputPatterns.Name, ErrorMessage = InputPatterns.NameMessage)]
    [Display(Name = "First Name")]
    public string FirstName { get; set; } = string.Empty;

    [Required, MaxLength(100)]
    [RegularExpression(InputPatterns.Name, ErrorMessage = InputPatterns.NameMessage)]
    [Display(Name = "Middle Name")]
    public string MiddleName { get; set; } = string.Empty;

    [Required, MaxLength(100)]
    [RegularExpression(InputPatterns.Name, ErrorMessage = InputPatterns.NameMessage)]
    [Display(Name = "Last Name")]
    public string LastName { get; set; } = string.Empty;

    [Required, PastDate, DataType(DataType.Date)]
    [Display(Name = "Date of Birth")]
    public DateTime DateOfBirth { get; set; }

    [Required, MaxLength(20)]
    [Display(Name = "Gender")]
    public string Gender { get; set; } = string.Empty;

    [Required, RegularExpression(InputPatterns.Phone, ErrorMessage = InputPatterns.PhoneMessage), MaxLength(30)]
    [Display(Name = "Phone Number")]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required, EmailAddress, MaxLength(256)]
    [Display(Name = "Email Address")]
    public string Email { get; set; } = string.Empty;

    [Required, MaxLength(500)]
    [Display(Name = "Address")]
    public string Address { get; set; } = string.Empty;

    // ── Emergency Contact Information ───────────────────────────────────────────

    [Required, MaxLength(200)]
    [Display(Name = "Contact Person's Full Name")]
    public string EmergencyContactName { get; set; } = string.Empty;

    [Required, MaxLength(50)]
    [Display(Name = "Relationship")]
    public string EmergencyContactRelationship { get; set; } = string.Empty;

    [Required, RegularExpression(InputPatterns.Phone, ErrorMessage = InputPatterns.PhoneMessage), MaxLength(20)]
    [Display(Name = "Emergency Contact Phone")]
    public string EmergencyContactPhone { get; set; } = string.Empty;

    // ── Medical Information (optional) ─────────────────────────────────────────

    [MaxLength(5)]
    [Display(Name = "Blood Group")]
    public string? BloodType { get; set; }

    [MaxLength(500)]
    [Display(Name = "Known Allergies")]
    public string? Allergies { get; set; }

    [MaxLength(500)]
    [Display(Name = "Existing Medical Conditions")]
    public string? ChronicConditions { get; set; }

    [MaxLength(500)]
    [Display(Name = "Current Medications")]
    public string? CurrentMedications { get; set; }
}
