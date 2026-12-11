namespace ClinicAppointmentSystem.Services;

/// <summary>
/// Sends emails. The SMTP implementation reads credentials from user secrets
/// (never from appsettings.json). When SMTP is not configured or sending fails,
/// returns false so the caller can log the error and use the development fallback.
/// </summary>
public interface IEmailSender
{
    /// <summary>
    /// Sends a 6-digit verification code email.
    /// Returns true if the email was sent successfully, false if SMTP is
    /// not configured or the send failed.
    /// Never throws — the caller should check the return value.
    /// </summary>
    Task<bool> SendVerificationEmailAsync(string toEmail, string toName, string code, CancellationToken ct = default);

    /// <summary>Sends a link to set/reset a password. <paramref name="isActivation"/> only changes the wording.</summary>
    Task<bool> SendPasswordLinkEmailAsync(string toEmail, string toName, string link, bool isActivation, CancellationToken ct = default);
}
