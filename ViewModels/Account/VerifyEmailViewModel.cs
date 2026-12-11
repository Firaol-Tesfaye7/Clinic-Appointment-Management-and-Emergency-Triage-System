using System.ComponentModel.DataAnnotations;

namespace ClinicAppointmentSystem.ViewModels.Account;

/// <summary>
/// View model for the email verification page.
/// The user enters a 6-digit code to confirm their email address.
/// </summary>
public class VerifyEmailViewModel
{
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    [RegularExpression(@"^\d{6}$", ErrorMessage = "Code must be exactly 6 digits.")]
    [StringLength(6, MinimumLength = 6, ErrorMessage = "Code must be exactly 6 digits.")]
    [Display(Name = "Verification Code")]
    public string Code { get; set; } = string.Empty;
}
