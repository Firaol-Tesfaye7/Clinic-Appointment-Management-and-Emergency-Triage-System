using System.ComponentModel.DataAnnotations;

namespace ClinicAppointmentSystem.Models;

/// <summary>
/// A registration awaiting email verification. The real ApplicationUser/PatientProfile is created
/// ONLY after the six-digit code is verified, so unverified sign-ups never occupy an email/phone.
/// </summary>
public class PendingRegistration
{
    public int Id { get; set; }
    [Required, StringLength(256)] public string NormalizedEmail { get; set; } = string.Empty;
    [Required, StringLength(256)] public string Email { get; set; } = string.Empty;
    [Required, StringLength(100)] public string FirstName { get; set; } = string.Empty;
    [Required, StringLength(100)] public string MiddleName { get; set; } = string.Empty;
    [Required, StringLength(100)] public string LastName { get; set; } = string.Empty;
    public DateTime DateOfBirth { get; set; }
    [StringLength(20)] public string? Gender { get; set; }
    [Required, StringLength(30)] public string PhoneNumber { get; set; } = string.Empty;
    [StringLength(300)] public string? Address { get; set; }
    [StringLength(100)] public string? EmergencyContactName { get; set; }
    [StringLength(50)] public string? EmergencyContactRelationship { get; set; }
    [StringLength(30)] public string? EmergencyContactPhone { get; set; }
    [StringLength(10)] public string? BloodType { get; set; }
    [StringLength(1000)] public string? Allergies { get; set; }
    [StringLength(1000)] public string? ChronicConditions { get; set; }
    [StringLength(1000)] public string? CurrentMedications { get; set; }

    /// <summary>ASP.NET Identity password hash (never the plaintext).</summary>
    [Required] public string PasswordHash { get; set; } = string.Empty;
    [Required, StringLength(128)] public string CodeHash { get; set; } = string.Empty;
    public DateTime CodeExpiresAt { get; set; }
    public int FailedAttempts { get; set; }
    public int SendCount { get; set; }
    public DateTime LastSentAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
