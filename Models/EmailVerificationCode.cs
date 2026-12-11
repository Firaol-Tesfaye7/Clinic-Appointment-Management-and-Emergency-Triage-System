using System.ComponentModel.DataAnnotations;

namespace ClinicAppointmentSystem.Models;

/// <summary>
/// Stores a hashed 6-digit email verification code for self-registered patients.
/// The plain code is NEVER stored — only its SHA-256 hash.
/// One active code per user at a time; older unused codes are invalidated
/// (IsUsed = true) when a new code is generated.
/// </summary>
public class EmailVerificationCode
{
    public int Id { get; set; }

    /// <summary>The user this code belongs to.</summary>
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;

    /// <summary>
    /// SHA-256 hash of the 6-digit code string (e.g. hash of "042917").
    /// Never store the plain code.
    /// </summary>
    public string CodeHash { get; set; } = string.Empty;

    /// <summary>UTC timestamp when this code expires (10 minutes from creation).</summary>
    public DateTime ExpiresAt { get; set; }

    /// <summary>Number of failed verification attempts. After 5 the code is locked.</summary>
    public int FailedAttempts { get; set; } = 0;

    /// <summary>True after a successful verification or when invalidated by a newer code.</summary>
    public bool IsUsed { get; set; } = false;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
