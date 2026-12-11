using System.Security.Claims;
using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Models;

namespace ClinicAppointmentSystem.Services;

/// <summary>Records who viewed protected health / financial information. Reads change no data, so they do not go through the domain-event pipeline.</summary>
public interface IPhiAccessAudit
{
    /// <summary>Writes one audit row. Never throws: clinical availability must not depend on the audit store (failures are logged).</summary>
    Task RecordAsync(ClaimsPrincipal user, string action, string entityName, string entityId, string description);
}

public sealed class PhiAccessAudit : IPhiAccessAudit
{
    private readonly ApplicationDbContext _db;
    private readonly IHttpContextAccessor _http;
    private readonly ILogger<PhiAccessAudit> _logger;

    public PhiAccessAudit(ApplicationDbContext db, IHttpContextAccessor http, ILogger<PhiAccessAudit> logger)
    { _db = db; _http = http; _logger = logger; }

    public async Task RecordAsync(ClaimsPrincipal user, string action, string entityName, string entityId, string description)
    {
        try
        {
            var role = user.FindFirst(ClaimTypes.Role)?.Value ?? "?";
            _db.AuditLogs.Add(new AuditLog
            {
                Action      = action,
                // Identifiers only - never clinical content - so the audit trail cannot itself leak patient data.
                Description = $"[{role}] {description}",
                EntityName  = entityName,
                EntityId    = entityId,
                UserId      = user.FindFirstValue(ClaimTypes.NameIdentifier),
                IpAddress   = _http.HttpContext?.Connection.RemoteIpAddress?.ToString(),
                CreatedAt   = DateTime.UtcNow
            });
            await _db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _db.ChangeTracker.Clear();
            _logger.LogError(ex, "PHI access audit write failed for {Action} {Entity}/{Id}", action, entityName, entityId);
        }
    }
}
