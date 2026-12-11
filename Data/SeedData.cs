using ClinicAppointmentSystem.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ClinicAppointmentSystem.Data;

/// <summary>
/// Seeds the database with:
///   - Four roles (Admin, Doctor, Receptionist, Patient)
///   - One admin user
///   - Three departments
///   - Six medical services
///   - Three doctor users + profiles
///   - One receptionist user
///   - Four patient users + profiles
///
/// All passwords follow the pattern:  Password123!
/// Call SeedData.InitializeAsync(app) from Program.cs after app.Build().
/// </summary>
public static class SeedData
{
    // ── Role constants ────────────────────────────────────────────────────────
    public const string AdminRole        = "Admin";
    public const string DoctorRole       = "Doctor";
    public const string ReceptionistRole = "Receptionist";
    public const string PatientRole      = "Patient";
    public const string TriageNurseRole  = "TriageNurse";

    private const string DefaultPassword = "Password123!";

    /// <summary>
    /// Production-safe startup: optional migration, roles, and (only when no admin exists) a
    /// bootstrap administrator taken from configuration. Demo accounts/data are created ONLY when
    /// running in Development AND Seed:DemoData=true.
    /// </summary>
    public static async Task InitializeAsync(IServiceProvider serviceProvider, IConfiguration config, IHostEnvironment env)
    {
        using (var scope = serviceProvider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("SeedData");

            var autoMigrate = config.GetValue("Database:ApplyMigrationsOnStartup", env.IsDevelopment());
            if (autoMigrate)
            {
                logger.LogInformation("Applying pending migrations (Database:ApplyMigrationsOnStartup=true).");
                await db.Database.MigrateAsync();
            }
            else if ((await db.Database.GetPendingMigrationsAsync()).Any())
            {
                throw new InvalidOperationException(
                    "The database has pending migrations. Apply the idempotent SQL script (see Docs/DEPLOYMENT_GUIDE.md) " +
                    "or set Database:ApplyMigrationsOnStartup=true for a controlled one-off start.");
            }

            foreach (var r in new[] { AdminRole, DoctorRole, ReceptionistRole, PatientRole, TriageNurseRole })
                await EnsureRoleAsync(roleManager, r);

            var admins = await userManager.GetUsersInRoleAsync(AdminRole);
            if (admins.Count == 0)
            {
                var email = config["Bootstrap:AdminEmail"];
                var password = config["Bootstrap:AdminPassword"];
                if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
                {
                    logger.LogWarning("No administrator exists and Bootstrap:AdminEmail / Bootstrap:AdminPassword are not set. " +
                                      "Nobody will be able to sign in as admin until they are configured.");
                }
                else
                {
                    var admin = new ApplicationUser
                    {
                        UserName = email, Email = email, FirstName = "System", LastName = "Administrator",
                        EmailConfirmed = true, IsActive = true, MustChangePassword = true
                    };
                    var res = await userManager.CreateAsync(admin, password);
                    if (!res.Succeeded)
                        throw new InvalidOperationException("Bootstrap admin creation failed: " +
                            string.Join("; ", res.Errors.Select(e => e.Description)));
                    await userManager.AddToRoleAsync(admin, AdminRole);
                    logger.LogWarning("Bootstrap administrator {Email} created. Password change is required at first login. " +
                                      "Remove Bootstrap:AdminPassword from configuration now.", email);
                }
            }
        }

        if (env.IsDevelopment() && config.GetValue("Seed:DemoData", false))
            await SeedDemoAsync(serviceProvider);
    }

        /// <summary>DEVELOPMENT ONLY demo data (fake users with a well-known password).</summary>
    private static async Task SeedDemoAsync(IServiceProvider serviceProvider)
    {
        // Resolve scoped services (DbContext, UserManager, RoleManager)
        using var scope = serviceProvider.CreateScope();
        var db          = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

        // Apply any pending migrations automatically on startup.

        // ── 0. ONE-TIME FIX: set pre-migration schedules to Approved ───────────────
        // The ScheduleApproval migration adds ApprovalStatus with a DB default of 0
        // (Pending). Pre-existing schedules have no RequestedByUserId (they were
        // created by the old direct-create code). We set those to Approved so they
        // remain bookable. This does NOT touch AutoApproved (already correct),
        // Pending rows with a RequestedByUserId (genuine new requests), or Declined.
        //
        // *** REMOVE THIS BLOCK AFTER IT HAS RUN ONCE ***
        // After your database has been through one startup with this code, all
        // existing schedules are Approved. Delete the block below (lines from
        // the "ONE-TIME FIX" comment to the closing brace before the "1. Roles"
        // comment) to prevent it from running on every startup. New schedules
        // created by the service always have an explicit ApprovalStatus set.
        {
            var oldSchedules = await db.DoctorSchedules
                .Where(s => s.ApprovalStatus == ScheduleApprovalStatus.Pending
                         && s.RequestedByUserId == null)
                .ToListAsync();

            if (oldSchedules.Count > 0)
            {
                foreach (var s in oldSchedules)
                    s.ApprovalStatus = ScheduleApprovalStatus.Approved;

                await db.SaveChangesAsync();
                Console.WriteLine(
                    $"[SeedData] One-time fix: set {oldSchedules.Count} pre-existing schedule(s) to Approved.");
            }
        }

        // ── 1. Roles ──────────────────────────────────────────────────────────
        await EnsureRoleAsync(roleManager, AdminRole);
        await EnsureRoleAsync(roleManager, DoctorRole);
        await EnsureRoleAsync(roleManager, ReceptionistRole);
        await EnsureRoleAsync(roleManager, PatientRole);
        await EnsureRoleAsync(roleManager, TriageNurseRole);

        // ── 2. Admin user ─────────────────────────────────────────────────────
        await EnsureUserAsync(userManager, new ApplicationUser
        {
            UserName  = "admin@clinic.com",
            Email     = "admin@clinic.com",
            FirstName = "System",
            LastName  = "Administrator",
            EmailConfirmed = true,
            IsActive  = true
        }, DefaultPassword, AdminRole);

        // ── 3. Departments ────────────────────────────────────────────────────
        if (!await db.Departments.AnyAsync())
        {
            db.Departments.AddRange(
                new Department { Name = "General Practice",  Description = "Routine check-ups and primary care.", IconClass = "bi-heart-pulse",   IsActive = true },
                new Department { Name = "Cardiology",        Description = "Heart and cardiovascular care.",       IconClass = "bi-activity",       IsActive = true },
                new Department { Name = "Emergency & Triage",Description = "Urgent and emergency medical care.",  IconClass = "bi-exclamation-triangle", IsActive = true }
            );
            await db.SaveChangesAsync();
        }

        var generalDept   = await db.Departments.FirstAsync(d => d.Name == "General Practice");
        var cardioDept    = await db.Departments.FirstAsync(d => d.Name == "Cardiology");
        var emergencyDept = await db.Departments.FirstAsync(d => d.Name == "Emergency & Triage");

        // ── 4. Medical services ───────────────────────────────────────────────
        if (!await db.MedicalServices.AnyAsync())
        {
            db.MedicalServices.AddRange(
                new MedicalService { Name = "General Consultation", DepartmentId = generalDept.Id,   DurationMinutes = 30, Fee = 50m,  IsActive = true, Description = "Standard consultation with a GP." },
                new MedicalService { Name = "Blood Pressure Check",  DepartmentId = generalDept.Id,   DurationMinutes = 15, Fee = 20m,  IsActive = true, Description = "Quick BP measurement and review." },
                new MedicalService { Name = "Full Blood Panel",      DepartmentId = generalDept.Id,   DurationMinutes = 20, Fee = 80m,  IsActive = true, Description = "Comprehensive blood test." },
                new MedicalService { Name = "ECG",                   DepartmentId = cardioDept.Id,    DurationMinutes = 30, Fee = 120m, IsActive = true, Description = "Electrocardiogram for heart rhythm." },
                new MedicalService { Name = "Cardiac Consultation",  DepartmentId = cardioDept.Id,    DurationMinutes = 45, Fee = 150m, IsActive = true, Description = "In-depth cardiology assessment." },
                new MedicalService { Name = "Emergency Assessment",  DepartmentId = emergencyDept.Id, DurationMinutes = 60, Fee = 200m, IsActive = true, Description = "Urgent clinical assessment." }
            );
            await db.SaveChangesAsync();
        }

        // ── 5. Doctor users + profiles ────────────────────────────────────────
        var doctorSeeds = new[]
        {
            new { Email = "dr.amara@clinic.com",  First = "Amara",  Last = "Bekele",    Spec = "General Practitioner", Dept = generalDept.Id,   License = "GP-10021", Years = 8  },
            new { Email = "dr.solomon@clinic.com",First = "Solomon", Last = "Tesfaye",  Spec = "Cardiologist",         Dept = cardioDept.Id,    License = "CD-20045", Years = 14 },
            new { Email = "dr.tigist@clinic.com", First = "Tigist",  Last = "Haile",    Spec = "Emergency Physician",  Dept = emergencyDept.Id, License = "EM-30088", Years = 6  }
        };

        foreach (var seed in doctorSeeds)
        {
            var user = await EnsureUserAsync(userManager, new ApplicationUser
            {
                UserName  = seed.Email,
                Email     = seed.Email,
                FirstName = seed.First,
                LastName  = seed.Last,
                EmailConfirmed = true,
                IsActive  = true
            }, DefaultPassword, DoctorRole);

            if (user != null && !await db.DoctorProfiles.AnyAsync(d => d.UserId == user.Id))
            {
                db.DoctorProfiles.Add(new DoctorProfile
                {
                    UserId           = user.Id,
                    Specialization   = seed.Spec,
                    DepartmentId     = seed.Dept,
                    LicenseNumber    = seed.License,
                    YearsOfExperience = seed.Years,
                    Bio              = $"Dr. {seed.Last} has {seed.Years} years of experience in {seed.Spec}.",
                    IsActive         = true
                });
            }
        }
        await db.SaveChangesAsync();

        // ── 6. Receptionist ───────────────────────────────────────────────────
        await EnsureUserAsync(userManager, new ApplicationUser
        {
            UserName  = "receptionist@clinic.com",
            Email     = "receptionist@clinic.com",
            FirstName = "Hana",
            LastName  = "Girma",
            EmailConfirmed = true,
            IsActive  = true
        }, DefaultPassword, ReceptionistRole);

        // ── 6b. Triage Nurses ──────────────────────────────────────────────────
        var nurseSeeds = new[]
        {
            new { Email = "nurse.marta@clinic.com", First = "Marta",  Last = "Assefa",  Dept = emergencyDept.Id, License = "RN-40012", Years = 5 },
            new { Email = "nurse.yonas@clinic.com", First = "Yonas",  Last = "Bekele",  Dept = emergencyDept.Id, License = "RN-40047", Years = 3 }
        };

        foreach (var seed in nurseSeeds)
        {
            var user = await EnsureUserAsync(userManager, new ApplicationUser
            {
                UserName       = seed.Email,
                Email          = seed.Email,
                FirstName      = seed.First,
                LastName       = seed.Last,
                EmailConfirmed = true,
                IsActive       = true
            }, DefaultPassword, TriageNurseRole);

            if (user != null && !await db.NurseProfiles.AnyAsync(n => n.UserId == user.Id))
            {
                db.NurseProfiles.Add(new NurseProfile
                {
                    UserId             = user.Id,
                    DepartmentId       = seed.Dept,
                    LicenseNumber      = seed.License,
                    YearsOfExperience  = seed.Years,
                    Bio                = $"{seed.First} {seed.Last} is a triage nurse with {seed.Years} years of experience.",
                    Availability       = NurseAvailabilityStatus.Available,
                    MaxConcurrentCases = 3,
                    IsActive           = true
                });
            }
        }
        await db.SaveChangesAsync();

        // ── 7. Patient users + profiles ───────────────────────────────────────
        var patientSeeds = new[]
        {
            new { Email = "patient.abel@clinic.com",    First = "Abel",    Last = "Tadesse",  Blood = "O+",  DOB = new DateTime(1990, 5, 12) },
            new { Email = "patient.meron@clinic.com",   First = "Meron",   Last = "Alemu",    Blood = "A+",  DOB = new DateTime(1985, 9, 3)  },
            new { Email = "patient.dawit@clinic.com",   First = "Dawit",   Last = "Woldemariam", Blood = "B-", DOB = new DateTime(2000, 1, 25) },
            new { Email = "patient.selam@clinic.com",   First = "Selam",   Last = "Negash",   Blood = "AB+", DOB = new DateTime(1978, 11, 7) }
        };

        foreach (var seed in patientSeeds)
        {
            var user = await EnsureUserAsync(userManager, new ApplicationUser
            {
                UserName       = seed.Email,
                Email          = seed.Email,
                FirstName      = seed.First,
                LastName       = seed.Last,
                DateOfBirth    = seed.DOB,
                EmailConfirmed = true,
                IsActive       = true
            }, DefaultPassword, PatientRole);

            if (user != null && !await db.PatientProfiles.AnyAsync(p => p.UserId == user.Id))
            {
                db.PatientProfiles.Add(new PatientProfile
                {
                    UserId    = user.Id,
                    BloodType = seed.Blood,
                    Allergies = "None known",
                    Address   = "Addis Ababa, Ethiopia"
                });
            }
        }
        await db.SaveChangesAsync();

        // ── 8. Sample triage cases (one of each priority) ──────────────────────
        if (!await db.TriageCases.AnyAsync())
        {
            var abelProfile = await db.PatientProfiles
                .FirstOrDefaultAsync(p => p.User.Email == "patient.abel@clinic.com");
            var receptionist = await db.Users
                .FirstOrDefaultAsync(u => u.Email == "receptionist@clinic.com");

            db.TriageCases.AddRange(
                new TriageCase
                {
                    CaseNumber           = $"TRG-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..6].ToUpper()}",
                    PatientProfileId    = abelProfile?.Id,
                    ChiefComplaint       = "Severe chest pain and shortness of breath",
                    Symptoms            = "Patient reports crushing chest pain radiating to left arm. Pale, diaphoretic.",
                    TemperatureCelsius   = 36.8m,
                    PulseRate            = 135,
                    BloodPressureSystolic = 85,
                    BloodPressureDiastolic = 55,
                    RespiratoryRate     = 28,
                    OxygenSaturation    = 88,
                    SuggestedPriority   = TriagePriority.Critical,
                    AssignedPriority    = TriagePriority.Critical,
                    Status              = TriageCaseStatus.AwaitingNurse,
                    ArrivedAt           = DateTime.UtcNow.AddMinutes(-5),
                    SubmittedByUserId   = receptionist?.Id ?? "",
                    CreatedAt           = DateTime.UtcNow
                },
                new TriageCase
                {
                    CaseNumber           = $"TRG-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..6].ToUpper()}",
                    WalkInName           = "Walk-in Patient: Dawit G.",
                    WalkInAge            = 34,
                    WalkInGender         = "Male",
                    PatientProfileId    = null,
                    ChiefComplaint       = "High fever with body aches",
                    Symptoms            = "Fever for 3 days, body aches, mild headache. No chest pain.",
                    TemperatureCelsius   = 39.2m,
                    PulseRate            = 115,
                    BloodPressureSystolic = 130,
                    BloodPressureDiastolic = 85,
                    RespiratoryRate     = 22,
                    OxygenSaturation    = 95,
                    SuggestedPriority   = TriagePriority.Urgent,
                    AssignedPriority    = TriagePriority.Urgent,
                    Status              = TriageCaseStatus.AwaitingNurse,
                    ArrivedAt           = DateTime.UtcNow.AddMinutes(-15),
                    SubmittedByUserId   = receptionist?.Id ?? "",
                    CreatedAt           = DateTime.UtcNow
                },
                new TriageCase
                {
                    CaseNumber           = $"TRG-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..6].ToUpper()}",
                    WalkInName           = "Walk-in Patient: Sara M.",
                    WalkInAge            = 28,
                    WalkInGender         = "Female",
                    PatientProfileId    = null,
                    ChiefComplaint       = "Minor ankle sprain",
                    Symptoms            = "Twisted ankle while walking. Mild swelling, able to bear weight.",
                    TemperatureCelsius   = 37.0m,
                    PulseRate            = 78,
                    BloodPressureSystolic = 120,
                    BloodPressureDiastolic = 80,
                    RespiratoryRate     = 16,
                    OxygenSaturation    = 99,
                    SuggestedPriority   = TriagePriority.Normal,
                    AssignedPriority    = TriagePriority.Normal,
                    Status              = TriageCaseStatus.AwaitingNurse,
                    ArrivedAt           = DateTime.UtcNow.AddMinutes(-25),
                    SubmittedByUserId   = receptionist?.Id ?? "",
                    CreatedAt           = DateTime.UtcNow
                }
            );
            await db.SaveChangesAsync();
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static async Task EnsureRoleAsync(RoleManager<IdentityRole> roleManager, string roleName)
    {
        if (!await roleManager.RoleExistsAsync(roleName))
            await roleManager.CreateAsync(new IdentityRole(roleName));
    }

    /// <summary>
    /// Creates the user if it does not already exist, then adds it to the role.
    /// Returns the existing or newly created user.
    /// </summary>
    private static async Task<ApplicationUser?> EnsureUserAsync(
        UserManager<ApplicationUser> userManager,
        ApplicationUser user,
        string password,
        string role)
    {
        var existing = await userManager.FindByEmailAsync(user.Email!);
        if (existing != null)
            return existing;

        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            // Log errors to the console so you can diagnose seed failures easily.
            Console.WriteLine($"[SeedData] Failed to create {user.Email}:");
            foreach (var e in result.Errors)
                Console.WriteLine($"  - {e.Description}");
            return null;
        }

        await userManager.AddToRoleAsync(user, role);
        return user;
    }
}
