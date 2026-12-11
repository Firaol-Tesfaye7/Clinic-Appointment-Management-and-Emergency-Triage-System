using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Hubs;
using ClinicAppointmentSystem.Infrastructure;
using ClinicAppointmentSystem.Models;
using ClinicAppointmentSystem.Services;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// ── Fail fast on unsafe production configuration ─────────────────────────────
if (!builder.Environment.IsDevelopment())
{
    var cs = builder.Configuration.GetConnectionString("DefaultConnection");
    if (string.IsNullOrWhiteSpace(cs) || cs.Contains("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("ConnectionStrings:DefaultConnection must be provided via environment variables / secret store.");
    var secret = builder.Configuration["EmailVerification:HashSecret"];
    if (string.IsNullOrWhiteSpace(secret) || secret.Length < 32)
        throw new InvalidOperationException("EmailVerification:HashSecret must be set (>= 32 random chars) in production.");
}

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"),
        sql => sql.EnableRetryOnFailure()));

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = true;
    options.Password.RequiredLength = 8;
    options.SignIn.RequireConfirmedEmail = false; // unverified accounts cannot exist: they are created only after code verification
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.AllowedForNewUsers = true;
    options.User.RequireUniqueEmail = true;
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddClaimsPrincipalFactory<ClinicClaimsFactory>()
.AddDefaultTokenProviders();

builder.Services.AddClinicCookies(builder.Environment);
builder.Services.AddClinicRateLimiting();
builder.AddClinicDataProtection();

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IPhiAccessAudit, PhiAccessAudit>();
builder.Services.AddScoped<ISchedulingService, SchedulingService>();
builder.Services.AddScoped<IAppointmentService, AppointmentService>();
builder.Services.AddScoped<ITriageService, TriageService>();
builder.Services.AddScoped<IConsultationService, ConsultationService>();
builder.Services.AddScoped<ITriageNurseService, TriageNurseService>();
builder.Services.AddDomainEventing();
builder.Services.AddSignalR();
builder.Services.Configure<BackgroundServiceOptions>(builder.Configuration.GetSection(BackgroundServiceOptions.SectionName));
builder.Services.AddSingleton<IClockService, ClockService>();
builder.Services.AddHostedService<ReminderBackgroundService>();
builder.Services.AddHostedService<NoShowBackgroundService>();
builder.Services.AddHostedService<NurseShiftExpiryService>();
builder.Services.AddHostedService<TriageAssessmentTimeoutService>();
builder.Services.AddClinicMvc();
builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("Email"));
builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
builder.Services.AddSingleton<IDevCodeStore, DevCodeStore>();
builder.Services.AddScoped<IEmailVerificationService, EmailVerificationService>();
builder.Services.AddScoped<IRegistrationService, RegistrationService>();
builder.Services.AddSingleton<IPaymentEvidenceStorage, PaymentEvidenceStorage>();

if (builder.Configuration.GetValue("ForwardedHeaders:Enabled", false))
{
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
        // Only trust the reverse proxy you operate. Clear defaults (loopback only) and add yours via config.
        foreach (var ip in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? Array.Empty<string>())
            o.KnownProxies.Add(System.Net.IPAddress.Parse(ip));
    });
}

var app = builder.Build();

// Seeding / bootstrap. Failures are fatal in production (a half-initialised clinic system must not start).
try
{
    await SeedData.InitializeAsync(app.Services, app.Configuration, app.Environment);
}
catch (Exception ex)
{
    app.Logger.LogCritical(ex, "Startup initialisation failed.");
    if (!app.Environment.IsDevelopment()) throw;
}

ClinicTime.Configure(app.Services.GetRequiredService<IClockService>().ClinicTimeZone);

if (builder.Configuration.GetValue("ForwardedHeaders:Enabled", false)) app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/Home/StatusCode", "?code={0}");
app.UseHttpsRedirection();
app.UseClinicSecurityHeaders();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseMiddleware<MustChangePasswordMiddleware>();
app.UseAuthorization();

app.MapStaticAssets();
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}").WithStaticAssets();
app.MapHub<ClinicHub>("/clinicHub");
app.Run();

public partial class Program { }
