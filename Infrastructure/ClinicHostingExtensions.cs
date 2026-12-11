using System.Security.Claims;
using System.Threading.RateLimiting;
using ClinicAppointmentSystem.Infrastructure;
using ClinicAppointmentSystem.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace ClinicAppointmentSystem.Infrastructure;

/// <summary>Adds the "must change password" flag as a claim so a cheap middleware can enforce it.</summary>
public class ClinicClaimsFactory : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole>
{
    public ClinicClaimsFactory(UserManager<ApplicationUser> um, RoleManager<IdentityRole> rm, IOptions<IdentityOptions> o)
        : base(um, rm, o) { }

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var id = await base.GenerateClaimsAsync(user);
        if (user.MustChangePassword) id.AddClaim(new Claim(MustChangePasswordMiddleware.ClaimType, "1"));
        return id;
    }
}

public class MustChangePasswordMiddleware
{
    public const string ClaimType = "clinic:must_change_password";
    private readonly RequestDelegate _next;
    public MustChangePasswordMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext ctx)
    {
        if (ctx.User.Identity?.IsAuthenticated == true && ctx.User.HasClaim(c => c.Type == ClaimType))
        {
            var path = ctx.Request.Path;
            var allowed = path.StartsWithSegments("/Account/ChangePassword", StringComparison.OrdinalIgnoreCase)
                       || path.StartsWithSegments("/Account/Logout", StringComparison.OrdinalIgnoreCase)
                       || path.StartsWithSegments("/css") || path.StartsWithSegments("/js") || path.StartsWithSegments("/lib");
            if (!allowed)
            {
                ctx.Response.Redirect("/Account/ChangePassword");
                return;
            }
        }
        await _next(ctx);
    }
}

public static class ClinicHostingExtensions
{
    public const string AuthRateLimitPolicy = "auth";

    /// <summary>MVC with global antiforgery validation for every unsafe HTTP method.</summary>
    public static IMvcBuilder AddClinicMvc(this IServiceCollection services)
    {
        services.AddAntiforgery(o =>
        {
            o.Cookie.Name = ".Clinic.Antiforgery";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest; // HTTPS enforced by redirect/HSTS in production
        });
        services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o => o.MultipartBodyLengthLimit = 6 * 1024 * 1024);
        // Register the unread-notification count filter globally so the layout bell
        // badge is populated on every page load from the database, not from JS alone.
        services.AddScoped<UnreadNotificationFilter>();
        return services.AddControllersWithViews(o =>
        {
            o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
            o.Filters.AddService<UnreadNotificationFilter>();
        });
    }

    public static IServiceCollection AddClinicRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(AuthRateLimitPolicy, ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 15, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
        return services;
    }

    public static IServiceCollection AddClinicCookies(this IServiceCollection services, IHostEnvironment env)
    {
        services.ConfigureApplicationCookie(o =>
        {
            o.Cookie.Name = ".Clinic.Auth";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Lax;
            o.Cookie.SecurePolicy = env.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
            o.LoginPath = "/Account/Login";
            o.LogoutPath = "/Account/Logout";
            o.AccessDeniedPath = "/Account/AccessDenied";
            o.ExpireTimeSpan = TimeSpan.FromHours(8);
            o.SlidingExpiration = true;
            // API-style endpoints must answer 401/403 instead of redirecting to an HTML login page
            o.Events.OnRedirectToLogin = ctx => IsAjax(ctx.Request) ? Status(ctx.Response, 401) : Redirect(ctx);
            o.Events.OnRedirectToAccessDenied = ctx => IsAjax(ctx.Request) ? Status(ctx.Response, 403) : Redirect(ctx);
        });
        services.Configure<SecurityStampValidatorOptions>(o =>
            o.ValidationInterval = env.IsDevelopment() ? TimeSpan.FromMinutes(1) : TimeSpan.FromMinutes(5));
        return services;

        static bool IsAjax(HttpRequest r) =>
            string.Equals(r.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase)
            || r.Headers.Accept.ToString().Contains("application/json", StringComparison.OrdinalIgnoreCase);
        static Task Status(HttpResponse r, int code) { r.StatusCode = code; return Task.CompletedTask; }
        static Task Redirect(Microsoft.AspNetCore.Authentication.RedirectContext<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions> c)
        { c.Response.Redirect(c.RedirectUri); return Task.CompletedTask; }
    }

    public static void AddClinicDataProtection(this WebApplicationBuilder b)
    {
        var path = b.Configuration["DataProtection:KeysPath"];
        var dp = b.Services.AddDataProtection().SetApplicationName("ClinicAppointmentSystem");
        if (!string.IsNullOrWhiteSpace(path)) dp.PersistKeysToFileSystem(new DirectoryInfo(path));
        else if (!b.Environment.IsDevelopment())
            Console.WriteLine("[Startup] WARNING: DataProtection:KeysPath is not set. Login cookies and verification links will be invalidated on every restart/redeploy.");
    }

    public static IApplicationBuilder UseClinicSecurityHeaders(this IApplicationBuilder app)
    {
        return app.Use(async (ctx, next) =>
        {
            var h = ctx.Response.Headers;
            h["X-Content-Type-Options"] = "nosniff";
            h["X-Frame-Options"] = "DENY";
            h["Referrer-Policy"] = "strict-origin-when-cross-origin";
            h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            h["Content-Security-Policy"] =
                "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline' https://cdn.jsdelivr.net; " +
                "font-src 'self' https://cdn.jsdelivr.net data:; img-src 'self' data:; connect-src 'self' wss: ws:; " +
                "frame-ancestors 'none'; base-uri 'self'; form-action 'self'; object-src 'none'";
            if (ctx.Request.Path.StartsWithSegments("/Account") || ctx.Request.Path.StartsWithSegments("/Patient")
                || ctx.Request.Path.StartsWithSegments("/Receptionist") || ctx.Request.Path.StartsWithSegments("/Doctor")
                || ctx.Request.Path.StartsWithSegments("/Admin") || ctx.Request.Path.StartsWithSegments("/Triage")
                || ctx.Request.Path.StartsWithSegments("/TriageNurse"))
            {
                h["Cache-Control"] = "no-store"; // never cache pages containing patient data
            }
            await next();
        });
    }
}
