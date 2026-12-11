using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClinicAppointmentSystem.Services;

/// <summary>
/// SMTP email sender using System.Net.Mail (built into .NET — no extra NuGet
/// package needed). Reads SMTP settings from configuration (user secrets in
/// development, environment variables in production).
///
/// WHY System.Net.Mail NOT MailKit:
///   System.Net.Mail.SmtpClient is built into the .NET runtime — no NuGet
///   install needed. Microsoft recommends MailKit for high-throughput
///   production scenarios, but for this educational project with one email
///   every few minutes, System.Net.Mail is sufficient and keeps the
///   dependency list short.
///
/// SECURITY:
///   SMTP credentials are read from the "Email" configuration section.
///   In development these come from dotnet user-secrets (never committed).
///   In production they come from environment variables.
///   The password is NEVER written to logs, appsettings.json, or source control.
/// </summary>
public class SmtpEmailSender : IEmailSender
{
    private readonly EmailSettings? _settings;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(
        IOptions<EmailSettings> settings,
        ILogger<SmtpEmailSender> logger)
    {
        _settings = settings.Value;
        _logger   = logger;

        // Log whether SMTP is configured (without revealing the password)
        if (string.IsNullOrEmpty(_settings?.Host) || string.IsNullOrEmpty(_settings?.Password))
        {
            _logger.LogWarning(
                "[EmailSender] SMTP not configured (Email:Host or Email:Password missing). " +
                "Emails will use the development fallback (code logged to console).");
        }
    }

    public Task<bool> SendVerificationEmailAsync(string toEmail, string toName, string code, CancellationToken ct = default) =>
        SendAsync(toEmail, toName, "FLIY Clinic — Your Email Verification Code",
            $@"<h2 style=""color:#0d6efd"">FLIY Clinic Email Verification</h2>
<p>Hello {WebUtility.HtmlEncode(toName)},</p>
<p>Please use the following code to complete your registration:</p>
<p style=""font-size:2.5rem;font-weight:bold;letter-spacing:.3em;text-align:center;padding:20px;background:#f0f6ff;border-radius:8px;margin:16px 0"">{code}</p>
<p style=""color:#6c757d"">This code expires in 10 minutes. Nobody from the clinic will ever ask you for it.</p>
<p style=""font-size:.85rem;color:#6c757d"">If you did not register for FLIY Clinic, please ignore this email.</p>", ct);

    public Task<bool> SendPasswordLinkEmailAsync(string toEmail, string toName, string link, bool isActivation, CancellationToken ct = default) =>
        SendAsync(toEmail, toName,
            isActivation ? "FLIY Clinic — Activate your account" : "FLIY Clinic — Reset your password",
            $@"<h2 style=""color:#0d6efd"">{(isActivation ? "Activate your FLIY Clinic account" : "Reset your password")}</h2>
<p>Hello {WebUtility.HtmlEncode(toName)},</p>
<p>{(isActivation ? "The clinic has created an account for you. Choose a password to activate it:" : "We received a request to reset your password. Choose a new password here:")}</p>
<p style=""text-align:center;margin:24px 0""><a href=""{WebUtility.HtmlEncode(link)}"" style=""background:#0d6efd;color:#fff;padding:12px 24px;border-radius:6px;text-decoration:none"">Choose password</a></p>
<p style=""color:#6c757d"">This link can be used once and expires soon. If you did not expect this email, ignore it — your account is unchanged.</p>", ct);

    private async Task<bool> SendAsync(string toEmail, string toName, string subject, string innerHtml, CancellationToken ct)
    {
        if (_settings == null || string.IsNullOrEmpty(_settings.Host) || string.IsNullOrEmpty(_settings.Password))
            return false; // caller falls back (Development only) or reports failure
        try
        {
            var from = new MailAddress(_settings.From ?? _settings.Username!, "FLIY Clinic");
            using var client = new SmtpClient(_settings.Host, _settings.Port == 0 ? 587 : _settings.Port)
            {
                EnableSsl = true,
                Credentials = new NetworkCredential(_settings.Username, _settings.Password),
                DeliveryMethod = SmtpDeliveryMethod.Network,
                Timeout = 20000
            };
            using var message = new MailMessage(from, new MailAddress(toEmail, toName))
            {
                Subject = subject,
                IsBodyHtml = true,
                Body = $@"<!DOCTYPE html><html><body style=""font-family:Arial,sans-serif;max-width:480px;margin:0 auto;padding:20px"">{innerHtml}</body></html>"
            };
            await client.SendMailAsync(message, ct);
            _logger.LogInformation("[EmailSender] Email '{Subject}' sent to {Email}.", subject, toEmail);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[EmailSender] Failed to send '{Subject}' to {Email}.", subject, toEmail);
            return false;
        }
    }
}

/// <summary>
/// Strongly-typed SMTP settings, bound from the "Email" configuration section.
/// In development these are stored in user secrets (dotnet user-secrets).
/// </summary>
public class EmailSettings
{
    public string? Host { get; set; }       // smtp.gmail.com
    public int Port { get; set; }           // 587
    public string? Username { get; set; }   // SMTP login (set via environment/secret store)
    public string? Password { get; set; }    // Gmail app password (from user secrets)
    public string? From { get; set; }        // Display from address (optional)
}
