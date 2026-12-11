using System.Security.Cryptography;
using System.Text;
using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.ViewModels.Account;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ClinicAppointmentSystem.Services;

public interface IRegistrationService
{
    /// <summary>Validates and stores a PENDING registration; returns the plaintext code to e-mail. No account is created.</summary>
    Task<(bool Success, string? Field, string? Error, string? Code)> BeginAsync(RegisterViewModel vm);
    /// <summary>Verifies the code and, only on success, creates the user + patient profile atomically.</summary>
    Task<(CodeVerificationResult Result, string? Error, ApplicationUser? User)> CompleteAsync(string email, string code);
    Task<(bool Success, string? Error, string? Code, string? Name)> ResendAsync(string email);
    /// <summary>Next unique patient ID, e.g. PT-2026-000123 (DB sequence, collision-free).</summary>
    Task<string> NextPatientNumberAsync();
}

public class RegistrationService : IRegistrationService
{
    private const int MaxAttempts = 5, MaxSends = 5, CodeMinutes = 10, PendingHours = 24, CooldownSeconds = 60;
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IPasswordHasher<ApplicationUser> _hasher;
    private readonly IClockService _clock;
    private readonly ILogger<RegistrationService> _log;
    private readonly byte[] _key;

    public RegistrationService(ApplicationDbContext db, UserManager<ApplicationUser> users, IPasswordHasher<ApplicationUser> hasher,
        IClockService clock, IConfiguration config, ILogger<RegistrationService> log)
    {
        _db = db; _users = users; _hasher = hasher; _clock = clock; _log = log;
        var secret = config["EmailVerification:HashSecret"];
        _key = string.IsNullOrEmpty(secret) ? RandomNumberGenerator.GetBytes(32) : Encoding.UTF8.GetBytes(secret);
    }

    public static string NewCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
    private string Hash(string code) => Convert.ToBase64String(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(code)));

    public async Task<(bool, string?, string?, string?)> BeginAsync(RegisterViewModel vm)
    {
        var email = vm.Email.Trim();
        var norm = _users.NormalizeEmail(email)!;
        var phone = InputPatterns.NormalizePhone(vm.PhoneNumber);

        // password policy = the same validators Identity applies at account creation
        var probe = new ApplicationUser { UserName = email, Email = email };
        foreach (var v in _users.PasswordValidators)
        {
            var r = await v.ValidateAsync(_users, probe, vm.Password);
            if (!r.Succeeded) return (false, "Password", string.Join(" ", r.Errors.Select(e => e.Description)), null);
        }
        if (await _users.FindByEmailAsync(email) != null)
            return (false, "Email", "An account with this email address already exists. Try signing in or resetting your password.", null);
        if (await _db.Users.AnyAsync(u => u.PhoneNumber == phone))
            return (false, "PhoneNumber", "This phone number is already registered.", null);
        if (await _db.PendingRegistrations.AnyAsync(p => p.PhoneNumber == phone && p.NormalizedEmail != norm && p.CodeExpiresAt > DateTime.UtcNow))
            return (false, "PhoneNumber", "This phone number is already being registered with another email.", null);

        // opportunistic cleanup of abandoned sign-ups
        var cutoff = DateTime.UtcNow.AddHours(-PendingHours);
        await _db.PendingRegistrations.Where(p => p.CreatedAt < cutoff).ExecuteDeleteAsync();

        var pending = await _db.PendingRegistrations.FirstOrDefaultAsync(p => p.NormalizedEmail == norm);
        if (pending != null && (DateTime.UtcNow - pending.LastSentAt).TotalSeconds < CooldownSeconds)
            return (false, null, $"Please wait {CooldownSeconds} seconds before trying again.", null);
        if (pending == null)
        {
            pending = new PendingRegistration { NormalizedEmail = norm, CreatedAt = DateTime.UtcNow };
            _db.PendingRegistrations.Add(pending);
        }
        var code = NewCode();
        pending.Email = email;
        pending.FirstName = vm.FirstName.Trim(); pending.MiddleName = vm.MiddleName.Trim(); pending.LastName = vm.LastName.Trim();
        pending.DateOfBirth = vm.DateOfBirth.Date; pending.Gender = vm.Gender; pending.PhoneNumber = phone;
        pending.Address = vm.Address; pending.EmergencyContactName = vm.EmergencyContactName;
        pending.EmergencyContactRelationship = vm.EmergencyContactRelationship;
        pending.EmergencyContactPhone = InputPatterns.NormalizePhone(vm.EmergencyContactPhone);
        pending.BloodType = vm.BloodType; pending.Allergies = vm.Allergies;
        pending.ChronicConditions = vm.ChronicConditions; pending.CurrentMedications = vm.CurrentMedications;
        pending.PasswordHash = _hasher.HashPassword(probe, vm.Password);
        pending.CodeHash = Hash(code);
        pending.CodeExpiresAt = DateTime.UtcNow.AddMinutes(CodeMinutes);
        pending.FailedAttempts = 0; pending.SendCount = 1; pending.LastSentAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return (true, null, null, code);
    }

    public async Task<string> NextPatientNumberAsync()
    {
        // NOTE: cannot use _db.Database.SqlQuery — EF wraps the SQL in a
        // subquery ("SELECT [Value] FROM (...)") and SQL Server rejects
        // NEXT VALUE FOR inside subqueries. So execute it via raw ADO.NET.
        var conn = _db.Database.GetDbConnection();
        var wasClosed = conn.State != System.Data.ConnectionState.Open;
        if (wasClosed) await conn.OpenAsync();
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT NEXT VALUE FOR PatientNumberSeq";
            // Enlist in the ambient EF transaction if one is active, otherwise
            // SqlClient rejects the command ("pending local transaction").
            var tx = _db.Database.CurrentTransaction;
            if (tx != null) cmd.Transaction = tx.GetDbTransaction();
            var seq = (long)(await cmd.ExecuteScalarAsync())!;
            return $"PT-{_clock.ClinicNow():yyyy}-{seq:D6}";
        }
        finally
        {
            if (wasClosed) await conn.CloseAsync();
        }
    }

    public async Task<(bool, string?, string?, string?)> ResendAsync(string email)
    {
        var norm = _users.NormalizeEmail(email.Trim())!;
        var p = await _db.PendingRegistrations.FirstOrDefaultAsync(x => x.NormalizedEmail == norm);
        if (p == null) return (true, null, null, null); // do not reveal whether a registration exists
        if ((DateTime.UtcNow - p.LastSentAt).TotalSeconds < CooldownSeconds)
            return (false, $"Please wait {CooldownSeconds} seconds before requesting another code.", null, null);
        if (p.SendCount >= MaxSends)
            return (false, "Too many codes requested. Please register again later.", null, null);
        var code = NewCode();
        p.CodeHash = Hash(code); p.CodeExpiresAt = DateTime.UtcNow.AddMinutes(CodeMinutes);
        p.FailedAttempts = 0; p.SendCount++; p.LastSentAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return (true, null, code, $"{p.FirstName} {p.LastName}");
    }

    public async Task<(CodeVerificationResult, string?, ApplicationUser?)> CompleteAsync(string email, string code)
    {
        var norm = _users.NormalizeEmail(email.Trim())!;
        var p = await _db.PendingRegistrations.AsNoTracking().FirstOrDefaultAsync(x => x.NormalizedEmail == norm);
        if (p == null) return (CodeVerificationResult.NotFound, null, null);
        if (DateTime.UtcNow > p.CodeExpiresAt) return (CodeVerificationResult.Expired, null, null);

        // Count the attempt atomically BEFORE checking, so parallel guesses cannot exceed the limit.
        await _db.PendingRegistrations.Where(x => x.Id == p.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.FailedAttempts, x => x.FailedAttempts + 1));
        var attempts = await _db.PendingRegistrations.Where(x => x.Id == p.Id).Select(x => x.FailedAttempts).FirstAsync();
        if (attempts > MaxAttempts) return (CodeVerificationResult.Locked, null, null);

        var ok = CryptographicOperations.FixedTimeEquals(
            Convert.FromBase64String(Hash(code.Trim())), Convert.FromBase64String(p.CodeHash));
        if (!ok) return (attempts >= MaxAttempts ? CodeVerificationResult.Locked : CodeVerificationResult.Invalid, null, null);

        var strategy = _db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync<(CodeVerificationResult, string?, ApplicationUser?)>(async () =>
        {
            _db.ChangeTracker.Clear();
            await using var tx = await _db.Database.BeginTransactionAsync();
            if (await _users.FindByEmailAsync(p.Email) != null)
                return (CodeVerificationResult.Invalid, "An account with this email already exists.", null);
            if (await _db.Users.AnyAsync(u => u.PhoneNumber == p.PhoneNumber))
                return (CodeVerificationResult.Invalid, "This phone number is already registered.", null);

            var user = new ApplicationUser
            {
                UserName = p.Email, Email = p.Email, FirstName = p.FirstName, MiddleName = p.MiddleName, LastName = p.LastName,
                DateOfBirth = p.DateOfBirth, Gender = p.Gender, PhoneNumber = p.PhoneNumber,
                EmailConfirmed = true, IsActive = true, CreatedAt = DateTime.UtcNow,
                PasswordHash = p.PasswordHash, SecurityStamp = Guid.NewGuid().ToString("N")
            };
            var create = await _users.CreateAsync(user);
            if (!create.Succeeded)
                return (CodeVerificationResult.Invalid, string.Join(" ", create.Errors.Select(e => e.Description)), null);
            var role = await _users.AddToRoleAsync(user, SeedData.PatientRole);
            if (!role.Succeeded) throw new InvalidOperationException("Could not assign Patient role.");

            _db.PatientProfiles.Add(new PatientProfile
            {
                UserId = user.Id,
                PatientNumber = await NextPatientNumberAsync(),
                Address = p.Address, BloodType = p.BloodType, Allergies = p.Allergies,
                ChronicConditions = p.ChronicConditions, CurrentMedications = p.CurrentMedications,
                EmergencyContactName = p.EmergencyContactName, EmergencyContactRelationship = p.EmergencyContactRelationship,
                EmergencyContactPhone = p.EmergencyContactPhone, CreatedAt = DateTime.UtcNow
            });
            _db.PendingRegistrations.Remove(await _db.PendingRegistrations.FirstAsync(x => x.Id == p.Id));
            try { await _db.SaveChangesAsync(); }
            catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("UX_AspNetUsers_PhoneNumber") == true)
            { return (CodeVerificationResult.Invalid, "This phone number is already registered.", null); }
            await tx.CommitAsync();
            return (CodeVerificationResult.Valid, null, user);
        });
    }
}
