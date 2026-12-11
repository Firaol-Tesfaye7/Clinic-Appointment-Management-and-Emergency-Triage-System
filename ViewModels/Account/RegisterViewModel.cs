using System.ComponentModel.DataAnnotations;

namespace ClinicAppointmentSystem.ViewModels.Account;

/// <summary>
/// ViewModel for patient self-registration.
/// Only the Patient role registers via this form.
/// Other roles are created by an Admin.
///
/// After submission, a 6-digit verification code is emailed. The account
/// is NOT active until the patient verifies their email.
/// </summary>
public class RegisterViewModel
{
    // ── Personal Information ───────────────────────────────────────────────────

    [Required, StringLength(100)]
    [RegularExpression(InputPatterns.Name, ErrorMessage = InputPatterns.NameMessage)]
    [Display(Name = "First Name")]
    public string FirstName { get; set; } = string.Empty;

    [Required, StringLength(100)]
    [RegularExpression(InputPatterns.Name, ErrorMessage = InputPatterns.NameMessage)]
    [Display(Name = "Middle Name")]
    public string MiddleName { get; set; } = string.Empty;

    [Required, StringLength(100)]
    [RegularExpression(InputPatterns.Name, ErrorMessage = InputPatterns.NameMessage)]
    [Display(Name = "Last Name")]
    public string LastName { get; set; } = string.Empty;

    [Required, PastDate]
    [DataType(DataType.Date)]
    [Display(Name = "Date of Birth")]
    public DateTime DateOfBirth { get; set; }

    [Required, StringLength(20)]
    [Display(Name = "Gender")]
    public string Gender { get; set; } = string.Empty;

    [Required, StringLength(30)]
    [RegularExpression(InputPatterns.Phone, ErrorMessage = InputPatterns.PhoneMessage)]
    [Display(Name = "Phone Number")]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(256)]
    [Display(Name = "Email Address")]
    public string Email { get; set; } = string.Empty;

    [Required, StringLength(500)]
    [Display(Name = "Address")]
    public string Address { get; set; } = string.Empty;

    // ── Account Information ─────────────────────────────────────────────────────

    [Required]
    [DataType(DataType.Password)]
    [StringLength(100, MinimumLength = 8,
        ErrorMessage = "Password must be at least 8 characters.")]
    [Display(Name = "Password")]
    public string Password { get; set; } = string.Empty;

    [Required]
    [DataType(DataType.Password)]
    [Compare("Password", ErrorMessage = "Passwords do not match.")]
    [Display(Name = "Confirm Password")]
    public string ConfirmPassword { get; set; } = string.Empty;

    // ── Emergency Contact Information ───────────────────────────────────────────

    [Required, StringLength(200)]
    [Display(Name = "Contact Person's Full Name")]
    public string EmergencyContactName { get; set; } = string.Empty;

    [Required, StringLength(50)]
    [Display(Name = "Relationship")]
    public string EmergencyContactRelationship { get; set; } = string.Empty;

    [Required, StringLength(20)]
    [RegularExpression(InputPatterns.Phone, ErrorMessage = InputPatterns.PhoneMessage)]
    [Display(Name = "Emergency Contact Phone")]
    public string EmergencyContactPhone { get; set; } = string.Empty;

    // ── Medical Information (all optional at registration) ──────────────────────

    [StringLength(5)]
    [Display(Name = "Blood Group")]
    public string? BloodType { get; set; }

    [StringLength(500)]
    [Display(Name = "Known Allergies")]
    public string? Allergies { get; set; }

    [StringLength(500)]
    [Display(Name = "Existing Medical Conditions")]
    public string? ChronicConditions { get; set; }

    [StringLength(500)]
    [Display(Name = "Current Medications")]
    public string? CurrentMedications { get; set; }
}
