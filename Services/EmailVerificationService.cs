using System.Security.Cryptography;
using System.Text;
using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace ClinicAppointmentSystem.Services;

/// <summary>
/// Implementation of IEmailVerificationService.
///
/// CODE GENERATION:
///   Uses System.Security.Cryptography.RandomNumberGenerator (NOT System.Random)
///   to generate a cryptographically secure 6-digit code. The code is zero-padded
///   (e.g. 042917) so values below 100000 are still 6 digits.
///
/// HASHING — HMAC-SHA256 with a server secret:
///   The code is hashed using HMAC-SHA256 with a server-side secret key read from
///   configuration ("EmailVerification:HashSecret"). Only the HMAC hash is stored
///   in the database — the plain code is returned to the caller for emailing and
///   then discarded.
///
///   HOW MUCH PROTECTION DOES THIS GIVE?
///   Honestly: not much for a 6-digit code. A 6-digit code has only 1,000,000
///   possibilities. Even with HMAC-SHA256, an attacker who has the database can
///   brute-force all 1,000,000 HMAC values in seconds. The HMAC secret only
///   helps if the attacker does NOT have database access but somehow has the
///   hash (unlikely). The real protection is:
///     1. The code expires in 10 minutes.
///     2. Maximum 5 wrong attempts before lockout.
///     3. The hash is never sent to the client.
///   The HMAC secret prevents a database attacker from computing hashes without
///   also compromising the server secret, but it does NOT make a 6-digit code
///   resistant to offline brute force. This is an honest limitation.
///
///   WHY HMAC INSTEAD OF PLAIN SHA-256?
///   Plain SHA-256 of "042917" produces the same hash every time and for every
///   installation. An attacker who knows the hash algorithm (it's in the source
///   code) can precompute all 1,000,000 hashes once and look up any code
///   instantly. HMAC-SHA256 with a per-installation secret means the attacker
///   must also obtain the secret to compute hashes, adding one more barrier.
///
/// COMPARISON:
///   Uses CryptographicOperations.FixedTimeEquals (constant time) to prevent
///   timing attacks.
///
/// INVALIDATION:
///   When a new code is generated, all previous unused codes for that user
///   are marked IsUsed = true. Only one active code exists at a time.
///
/// RATE LIMITING:
///   - One new code per user per 60 seconds.
///   - At most 5 codes per user per hour.
///   These are checked by CanResendAsync before GenerateAndStoreCodeAsync.
/// </summary>
public class EmailVerificationService : IEmailVerificationService
{
    private readonly ApplicationDbContext _db;
    private readonly ILogger<EmailVerificationService> _logger;
    private readonly byte[] _hmacKey;

    public EmailVerificationService(
        ApplicationDbContext db,
        ILogger<EmailVerificationService> logger,
        IConfiguration config)
    {
        _db     = db;
        _logger = logger;

        // Read the server secret from configuration. In development, this comes
        // from user secrets; in production from environment variables.
        // If not set, a random key is generated at startup (not persistent across
        // restarts — codes generated before a restart become unverifiable after).
        var secret = config["EmailVerification:HashSecret"];
        if (string.IsNullOrEmpty(secret))
        {
            // Generate a random key for this process. Codes from a previous
            // process run cannot be verified — the user must request a new code.
            _hmacKey = RandomNumberGenerator.GetBytes(32);
            _logger.LogWarning(
                "[EmailVerification] HashSecret not configured. Using a random " +
                "in-memory key — codes will not survive an app restart. " +
                "Set 'EmailVerification:HashSecret' via user secrets for persistence.");
        }
        else
        {
            _hmacKey = Encoding.UTF8.GetBytes(secret);
        }
    }

    public async Task<string> GenerateAndStoreCodeAsync(string userId, CancellationToken ct = default)
    {
        // ── Generate a cryptographically random 6-digit code ──────────────────
        // RandomNumberGenerator fills a byte array with unbiased random bytes.
        // We take 4 bytes and mod by 1_000_000 to get 0–999999, then zero-pad.
        var randomBytes = RandomNumberGenerator.GetBytes(4);
        var codeNumber   = BitConverter.ToInt32(randomBytes) & 0x7FFFFFFF; // positive
        var codeNumber6  = codeNumber % 1_000_000;
        var plainCode    = codeNumber6.ToString("D6"); // zero-padded 6 digits

        // ── Invalidate all previous unused codes for this user ────────────────
        var oldCodes = await _db.EmailVerificationCodes
            .Where(c => c.UserId == userId && !c.IsUsed)
            .ToListAsync(ct);

        foreach (var old in oldCodes)
            old.IsUsed = true;

        // ── Store the hashed new code ──────────────────────────────────────────
        _db.EmailVerificationCodes.Add(new EmailVerificationCode
        {
            UserId    = userId,
            CodeHash  = HashCode(plainCode),
            ExpiresAt = DateTime.UtcNow.AddMinutes(10),
            IsUsed    = false,
            FailedAttempts = 0,
            CreatedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);

        _logger.LogInformation(
            "[EmailVerification] New code generated for user {UserId}.", userId);

        return plainCode;
    }

    public async Task<CodeVerificationResult> VerifyCodeAsync(
        string userId, string code, CancellationToken ct = default)
    {
        // ── Find the most recent unused code for this user ─────────────────────
        var record = await _db.EmailVerificationCodes
            .Where(c => c.UserId == userId && !c.IsUsed)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (record == null)
            return CodeVerificationResult.NotFound;

        // ── Check expiry ───────────────────────────────────────────────────────
        if (DateTime.UtcNow > record.ExpiresAt)
            return CodeVerificationResult.Expired;

        // ── Check lockout (5 failed attempts) ──────────────────────────────────
        if (record.FailedAttempts >= 5)
            return CodeVerificationResult.Locked;

        // ── Constant-time hash comparison ──────────────────────────────────────
        var inputHash = HashCode(code);
        var storedHash = Convert.FromBase64String(record.CodeHash);
        var inputBytes = Convert.FromBase64String(inputHash);

        if (CryptographicOperations.FixedTimeEquals(inputBytes, storedHash))
        {
            // ── Correct code — mark used and return success ────────────────────
            record.IsUsed = true;
            await _db.SaveChangesAsync(ct);
            return CodeVerificationResult.Valid;
        }

        // ── Wrong code — increment attempts ────────────────────────────────────
        record.FailedAttempts++;
        await _db.SaveChangesAsync(ct);

        if (record.FailedAttempts >= 5)
            return CodeVerificationResult.Locked;

        return CodeVerificationResult.Invalid;
    }

    public async Task<(bool CanResend, string? Error)> CanResendAsync(
        string userId, CancellationToken ct = default)
    {
        // ── Rule 1: one new code per 60 seconds ────────────────────────────────
        var oneMinuteAgo = DateTime.UtcNow.AddSeconds(-60);
        var lastCode = await _db.EmailVerificationCodes
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (lastCode != null && lastCode.CreatedAt > oneMinuteAgo)
        {
            var waitSeconds = 60 - (int)(DateTime.UtcNow - lastCode.CreatedAt).TotalSeconds;
            return (false,
                $"Please wait {waitSeconds} second(s) before requesting a new code.");
        }

        // ── Rule 2: at most 5 codes per hour ───────────────────────────────────
        var oneHourAgo = DateTime.UtcNow.AddHours(-1);
        var codeCount = await _db.EmailVerificationCodes
            .Where(c => c.UserId == userId && c.CreatedAt > oneHourAgo)
            .CountAsync(ct);

        if (codeCount >= 5)
        {
            return (false,
                "You have requested too many codes in the last hour. Please try again later.");
        }

        return (true, null);
    }

    /// <summary>
    /// HMAC-SHA256 hash of the code using the server secret key.
    /// Returned as Base64 for storage in the database.
    /// The plain code is never persisted.
    /// </summary>
    private string HashCode(string code)
    {
        var bytes = Encoding.UTF8.GetBytes(code);
        var hash = HMACSHA256.HashData(_hmacKey, bytes);
        return Convert.ToBase64String(hash);
    }
}
