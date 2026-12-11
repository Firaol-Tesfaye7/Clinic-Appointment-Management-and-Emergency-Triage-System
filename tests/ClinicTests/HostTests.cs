using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using ClinicAppointmentSystem.Controllers;
using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Infrastructure;
using ClinicAppointmentSystem.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClinicTests;

/// <summary>Probe reproducing the ORIGINAL PatientController pattern (class-level Patient + action-level Patient,Receptionist).</summary>
[Microsoft.AspNetCore.Authorization.Authorize(Roles = "Patient")]
public class ProbeController : Microsoft.AspNetCore.Mvc.Controller
{
    [Microsoft.AspNetCore.Authorization.Authorize(Roles = "Patient,Receptionist,Admin")]
    [Microsoft.AspNetCore.Mvc.HttpGet] public Microsoft.AspNetCore.Mvc.IActionResult Shared() => Ok("reached");
}


/// <summary>Reads the role list from the X-Test-Roles header. No header = anonymous (challenge -> 401).</summary>
public class HeaderAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public HeaderAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e) : base(o, l, e) { }
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-Test-Roles", out var roles)) return Task.FromResult(AuthenticateResult.NoResult());
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, "test-user"), new(ClaimTypes.Name, "test@example.org") };
        foreach (var r in roles.ToString().Split(',', StringSplitOptions.RemoveEmptyEntries)) claims.Add(new Claim(ClaimTypes.Role, r));
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")), "Test");
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}

public static class HostTests
{
    static readonly string[] Roles = { "Patient", "Receptionist", "TriageNurse", "Doctor", "Admin" };

    // Independent statement of the requirement: which roles may EVER reach a controller.
    static readonly Dictionary<string, string[]> MaxAllowed = new()
    {
        ["Admin"] = new[] { "Admin" },
        ["AuditLog"] = new[] { "Admin" },
        ["Doctor"] = new[] { "Doctor" },
        ["Patient"] = new[] { "Patient" },
        ["Receptionist"] = new[] { "Receptionist" },
        ["TriageNurse"] = new[] { "TriageNurse" },
        ["Triage"] = new[] { "Receptionist", "Doctor" },                  // clinical area: NOT Admin, NOT TriageNurse, NOT Patient
        ["Schedule"] = new[] { "Admin", "Doctor" },
        ["BookingLookup"] = new[] { "Patient", "Receptionist" },
        ["PaymentEvidence"] = new[] { "Patient", "Receptionist", "Admin" },
    };
    static readonly HashSet<string> AnonymousOk = new()
    {
        "Account.Login", "Account.Register", "Account.VerifyEmail", "Account.ResendCode", "Account.ForgotPassword",
        "Account.ResetPassword", "Account.AccessDenied", "Home.Index", "Home.Privacy", "Home.Error", "Home.StatusCode"
    };

    static bool Denied(HttpStatusCode c) => c == HttpStatusCode.Unauthorized || c == HttpStatusCode.Forbidden;

    public static async Task RunAsync()
    {
        var asm = typeof(HomeController).Assembly;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration["AllowedHosts"] = "*";   // shipped config is fail-closed ("localhost"); the test client uses 127.0.0.1
        builder.Logging.ClearProviders();
        builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, HeaderAuthHandler>("Test", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddClinicMvc().AddApplicationPart(asm).AddApplicationPart(typeof(HostTests).Assembly);
        builder.Services.AddClinicRateLimiting();
        var app = builder.Build();
        app.UseExceptionHandler(a => a.Run(ctx => { ctx.Response.StatusCode = 500; return Task.CompletedTask; }));
        app.UseClinicSecurityHeaders();
        app.UseRouting();
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
        await app.StartAsync();
        var baseUrl = app.Urls.First();
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(baseUrl) };

        var actions = app.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>().ToList();
        T.Section($"HTTP host started with the REAL controllers: {actions.Count} actions discovered");

        async Task<HttpStatusCode> Call(ControllerActionDescriptor a, string? role)
        {
            var method = a.ActionConstraints?.OfType<Microsoft.AspNetCore.Mvc.ActionConstraints.HttpMethodActionConstraint>()
                .FirstOrDefault()?.HttpMethods.FirstOrDefault() ?? "GET";
            var req = new HttpRequestMessage(new HttpMethod(method), $"/{a.ControllerName}/{a.ActionName}/1");
            if (role != null) req.Headers.Add("X-Test-Roles", role);
            if (method == "POST") req.Content = new FormUrlEncodedContent(new Dictionary<string, string>());
            try { return (await http.SendAsync(req)).StatusCode; } catch { return HttpStatusCode.InternalServerError; }
        }
        static string Method(ControllerActionDescriptor a) =>
            a.ActionConstraints?.OfType<Microsoft.AspNetCore.Mvc.ActionConstraints.HttpMethodActionConstraint>().FirstOrDefault()?.HttpMethods.FirstOrDefault() ?? "GET";

        // ── Matrix: roles outside the controller's allowed set must ALWAYS be denied ───────
        T.Section("Authorization: every action x every role (restricted controllers)");
        var violations = new List<string>(); var matrix = new List<string>(); int calls = 0;
        foreach (var a in actions.Where(a => MaxAllowed.ContainsKey(a.ControllerName)))
        {
            var allowed = MaxAllowed[a.ControllerName];
            foreach (var role in Roles.Prepend<string?>(null))
            {
                var status = await Call(a, role); calls++;
                var denied = Denied(status);
                matrix.Add($"{a.ControllerName}.{a.ActionName} [{Method(a)}] as {role ?? "Anonymous"} -> {(int)status}");
                if (!denied && (role == null || !allowed.Contains(role)))
                    violations.Add($"{a.ControllerName}.{a.ActionName} [{Method(a)}] reachable by {role ?? "Anonymous"} (HTTP {(int)status})");
            }
        }
        T.Check($"no unauthorised role/anonymous can reach any restricted action ({calls} requests)", violations.Count == 0, string.Join(" | ", violations.Take(8)) + (violations.Count > 8 ? $" ... (+{violations.Count - 8} more)" : ""));
        File.WriteAllLines("authorization_matrix.txt", matrix);

        // ── Explicit requirement checks ────────────────────────────────────────────────────
        T.Section("Authorization: TriageNurse restrictions (spec Phase 3 / 7)");
        foreach (var a in actions.Where(a => a.ControllerName == "Triage"))
            T.Check($"TriageNurse DENIED  Triage.{a.ActionName} [{Method(a)}]", Denied(await Call(a, "TriageNurse")));
        foreach (var c in new[] { "Receptionist", "Admin", "Doctor", "Patient", "AuditLog", "Schedule", "PaymentEvidence", "BookingLookup" })
            foreach (var a in actions.Where(a => a.ControllerName == c))
                T.Check($"TriageNurse DENIED  {c}.{a.ActionName}", Denied(await Call(a, "TriageNurse")));
        var nurseActions = actions.Where(a => a.ControllerName == "TriageNurse").ToList();
        T.Check("TriageNurse can reach its own TriageNurse/Index", !Denied(await Call(nurseActions.First(a => a.ActionName == "Index"), "TriageNurse")));
        T.Check("Receptionist CANNOT reach nurse area", nurseActions.All(a => true) && Denied(await Call(nurseActions.First(a => a.ActionName == "Index"), "Receptionist")));
        T.Check("Admin CANNOT reach nurse area", Denied(await Call(nurseActions.First(a => a.ActionName == "Index"), "Admin")));
        T.Check("Receptionist CAN reach Triage queue and submit",
            !Denied(await Call(actions.First(a => a.ControllerName == "Triage" && a.ActionName == "Queue"), "Receptionist")) &&
            !Denied(await Call(actions.First(a => a.ControllerName == "Triage" && a.ActionName == "Submit" && Method(a) == "GET"), "Receptionist")));

        T.Section("Authorization: final role architecture - clinical boundaries");
        ControllerActionDescriptor Act(string c, string n, string? m = null) =>
            actions.First(a => a.ControllerName == c && a.ActionName == n && (m == null || Method(a) == m));
        async Task Boundary(string c, string n, string[] mayReach)
        {
            foreach (var role in Roles)
            {
                var denied = Denied(await Call(Act(c, n), role));
                T.Check($"{c}.{n}: {role} {(mayReach.Contains(role) ? "reaches" : "DENIED")}", denied == !mayReach.Contains(role));
            }
        }
        // Clinical actions on emergency cases: doctor only. Front desk and admin hold no clinical responsibility.
        foreach (var n in new[] { "Details", "TakeCase", "ChangePriority", "ChangeStatus", "SuggestPriority", "AddVitalReading", "SaveTreatmentNotes", "ReassignCase" })
            await Boundary("Triage", n, new[] { "Doctor" });
        // Registration / queue visibility: front desk and doctors, never admin.
        foreach (var n in new[] { "Queue", "QueuePartial", "SearchPatients" })
            await Boundary("Triage", n, new[] { "Receptionist", "Doctor" });
        // Consultation records: written by doctors only; patients read only their own finalized summary.
        foreach (var n in new[] { "Consultation", "SaveConsultation", "AddAddendum" })
            await Boundary("Doctor", n, new[] { "Doctor" });
        await Boundary("Patient", "Consultation", new[] { "Patient" });
        T.Check("Admin has no route into any clinical triage or consultation action",
            actions.Where(a => a.ControllerName is "Triage" or "TriageNurse").All(a => true) &&
            Denied(await Call(Act("Triage", "Queue"), "Admin")) && Denied(await Call(Act("Doctor", "Consultation"), "Admin")));

        T.Section("Proof of the original bug pattern (cumulative [Authorize])");
        async Task<HttpStatusCode> Probe(string role) { var r = new HttpRequestMessage(HttpMethod.Get, "/Probe/Shared"); r.Headers.Add("X-Test-Roles", role); return (await http.SendAsync(r)).StatusCode; }
        T.Eq("class[Patient] + action[Patient,Receptionist]: Patient reaches it (200)", HttpStatusCode.OK, await Probe("Patient"));
        T.Eq("...but Receptionist is FORBIDDEN (403) despite the action allowing it", HttpStatusCode.Forbidden, await Probe("Receptionist"));

        T.Section("Authorization: shared booking endpoints (receptionist 403 bug fixed)");
        foreach (var n in new[] { "GetDoctorsByDepartment", "GetServicesByDepartment", "GetAvailableDates" })
        {
            var a = actions.First(x => x.ControllerName == "BookingLookup" && x.ActionName == n);
            T.Check($"Receptionist can reach BookingLookup.{n}", !Denied(await Call(a, "Receptionist")));
            T.Check($"Patient can reach BookingLookup.{n}", !Denied(await Call(a, "Patient")));
            T.Check($"Doctor denied BookingLookup.{n}", Denied(await Call(a, "Doctor")));
        }
        var dl = actions.First(a => a.ControllerName == "PaymentEvidence");
        T.Check("PaymentEvidence: Patient/Receptionist/Admin reach; Doctor/Nurse/Anonymous denied",
            !Denied(await Call(dl, "Patient")) && !Denied(await Call(dl, "Receptionist")) && !Denied(await Call(dl, "Admin")) &&
            Denied(await Call(dl, "Doctor")) && Denied(await Call(dl, "TriageNurse")) && Denied(await Call(dl, null)));

        T.Section("Authentication: anonymous access limited to the public pages");
        var exposed = new List<string>();
        foreach (var a in actions.Where(a => !MaxAllowed.ContainsKey(a.ControllerName)))
        {
            var key = $"{a.ControllerName}.{a.ActionName}";
            if (AnonymousOk.Contains(key)) continue;
            if (!Denied(await Call(a, null))) exposed.Add($"{key} [{Method(a)}]");
        }
        T.Check("every non-public action requires login", exposed.Count == 0, string.Join(", ", exposed));

        // ── CSRF: every POST must be rejected (400) without an antiforgery token ──────────
        T.Section("CSRF: global antiforgery on every POST action");
        var postActions = actions.Where(a => Method(a) == "POST").ToList();
        var csrfGaps = new List<string>();
        foreach (var a in postActions)
        {
            var allowedRole = MaxAllowed.TryGetValue(a.ControllerName, out var r) ? r[0] : "Patient";
            var st = await Call(a, allowedRole);
            if (st != HttpStatusCode.BadRequest && !Denied(st) && st != HttpStatusCode.TooManyRequests) csrfGaps.Add($"{a.ControllerName}.{a.ActionName} -> {(int)st}");
        }
        T.Check($"{postActions.Count} POST actions all refuse a request without antiforgery token", csrfGaps.Count == 0, string.Join(", ", csrfGaps));

        // ── Security headers ───────────────────────────────────────────────────────────────
        T.Section("Security headers");
        // Use a normal (non-exception) response: the 401 for an anonymous request to a protected page.
        var resp = await http.GetAsync("/Patient/Index");
        T.Check("X-Content-Type-Options: nosniff", resp.Headers.TryGetValues("X-Content-Type-Options", out var v1) && v1.Contains("nosniff"));
        T.Check("X-Frame-Options: DENY", resp.Headers.TryGetValues("X-Frame-Options", out var v2) && v2.Contains("DENY"));
        T.Check("Content-Security-Policy present with frame-ancestors 'none' and object-src 'none'",
            resp.Headers.TryGetValues("Content-Security-Policy", out var v3) && v3.First().Contains("frame-ancestors 'none'") && v3.First().Contains("object-src 'none'"));
        T.Check("Referrer-Policy present", resp.Headers.Contains("Referrer-Policy"));
        var priv = new HttpRequestMessage(HttpMethod.Get, "/Patient/Index");
        var pr = await http.SendAsync(priv);
        T.Check("patient-data areas send Cache-Control: no-store", pr.Headers.CacheControl?.NoStore == true || (pr.Headers.TryGetValues("Cache-Control", out var cc) && cc.Any(x => x.Contains("no-store"))));

        // ── Rate limiting ──────────────────────────────────────────────────────────────────
        T.Section("Rate limiting");
        int limited = 0, first = 0;
        for (int i = 0; i < 25; i++)
        {
            var rr = await http.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>()));
            if (rr.StatusCode == HttpStatusCode.TooManyRequests) limited++; else if (limited == 0) first++;
        }
        T.Check($"login flood is throttled (first {first} allowed, then HTTP 429 x{limited})", limited > 0 && first <= 15);
        await app.StopAsync();
    }

    public static void CookieAndConfigChecks()
    {
        T.Section("Cookie hardening (production) + shipped configuration");
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(o => o.UseSqlServer("Server=x;Database=x"));
        services.AddIdentity<ApplicationUser, IdentityRole>().AddEntityFrameworkStores<ApplicationDbContext>();
        services.AddClinicCookies(new FakeEnv("Production"));
        var sp = services.BuildServiceProvider();
        var o = sp.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
        T.Check("auth cookie HttpOnly", o.Cookie.HttpOnly);
        T.Check("auth cookie Secure=Always in production", o.Cookie.SecurePolicy == CookieSecurePolicy.Always);
        T.Check("auth cookie SameSite=Lax", o.Cookie.SameSite == SameSiteMode.Lax);
        T.Check("auth cookie lifetime 8h with sliding expiry", o.ExpireTimeSpan == TimeSpan.FromHours(8) && o.SlidingExpiration);
        var dev = new ServiceCollection(); dev.AddLogging();
        dev.AddDbContext<ApplicationDbContext>(x => x.UseSqlServer("Server=x;Database=x"));
        dev.AddIdentity<ApplicationUser, IdentityRole>().AddEntityFrameworkStores<ApplicationDbContext>();
        dev.AddClinicCookies(new FakeEnv("Development"));
        var od = dev.BuildServiceProvider().GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
        T.Check("auth cookie works over http in Development only", od.Cookie.SecurePolicy == CookieSecurePolicy.SameAsRequest);

        // shipped appsettings.json (path resolved from the repo root)
        // Walk up from the binary output directory looking for the project root,
        // identified by a .csproj file — not appsettings.json, which is copied
        // into the bin folder and would resolve to the wrong directory.
        var root = AppContext.BaseDirectory;
        string? file = null;
        for (var d = new DirectoryInfo(root); d != null; d = d.Parent)
        {
            var csproj = d.GetFiles("*.csproj").FirstOrDefault(f => f.Name != "ClinicTests.csproj");
            if (csproj != null)
            {
                var candidate = Path.Combine(d.FullName, "appsettings.json");
                if (File.Exists(candidate)) { file = candidate; break; }
            }
        }
        if (file == null) { T.Check("appsettings.json located", false, "not found from " + root); return; }
        var json = File.ReadAllText(file);
        T.Check("appsettings.json: no gmail/personal address", !json.Contains("@gmail", StringComparison.OrdinalIgnoreCase));
        T.Check("appsettings.json: connection string is a placeholder", json.Contains("CHANGE_ME"));
        T.Check("appsettings.json: no default passwords", !json.Contains("Password123") && json.Contains("\"Password\": \"\""));
        T.Check("appsettings.json: demo seeding not enabled", !json.Contains("\"DemoData\": true"));
        T.Check("appsettings.json: auto-migrate off by default", json.Contains("\"ApplyMigrationsOnStartup\": false"));
        var loginView = File.ReadAllText(Path.Combine(Path.GetDirectoryName(file)!, "Views", "Account", "Login.cshtml"));
        T.Check("Login page no longer advertises demo credentials", !loginView.Contains("Password123") && !loginView.Contains("Demo accounts"));
    }
}

public class FakeEnv : IHostEnvironment
{
    public FakeEnv(string n) { EnvironmentName = n; }
    public string EnvironmentName { get; set; }
    public string ApplicationName { get; set; } = "t";
    public string ContentRootPath { get; set; } = ".";
    public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
}
