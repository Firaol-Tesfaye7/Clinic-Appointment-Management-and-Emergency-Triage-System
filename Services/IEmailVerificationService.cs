namespace ClinicAppointmentSystem.Services;

/// <summary>
/// Generates, stores (hashed), and verifies 6-digit email confirmation codes.
/// The plain code is returned to the caller (for emailing) but never persisted.
/// </summary>
public interface IEmailVerificationService
{
    /// <summary>
    /// Generates a cryptographically random 6-digit code, hashes it, stores
    /// the hash, and invalidates any previous unused codes for this user.
    /// Returns the PLAIN code (for the email sender — never store or log it).
    /// </summary>
    Task<string> GenerateAndStoreCodeAsync(string userId, CancellationToken ct = default);

    /// <summary>
    /// Verifies a code against the stored hash in constant time.
    /// On success, marks the code as used.
    /// On failure, increments the attempt counter (locks after 5).
    /// </summary>
    Task<CodeVerificationResult> VerifyCodeAsync(string userId, string code, CancellationToken ct = default);

    /// <summary>
    /// Checks whether the user can request a new code (rate limit).
    /// Returns (canResend, errorMessage).
    /// Rules: one new code per 60 seconds, at most 5 codes per hour.
    /// </summary>
    Task<(bool CanResend, string? Error)> CanResendAsync(string userId, CancellationToken ct = default);
}

/// <summary>
/// Result of verifying a code. Used by the controller to show the right message.
/// </summary>
public enum CodeVerificationResult
{
    /// <summary>Code is correct — user is now confirmed.</summary>
    Valid,

    /// <summary>No active (unused, unexpired, unlocked) code exists for this user.</summary>
    NotFound,

    /// <summary>The code has expired (10 minutes elapsed).</summary>
    Expired,

    /// <summary>The code was already used successfully.</summary>
    AlreadyUsed,

    /// <summary>5 wrong attempts — the code is locked, user must request a new one.</summary>
    Locked,

    /// <summary>Wrong code, but not yet locked (attempt count incremented).</summary>
    Invalid
}
