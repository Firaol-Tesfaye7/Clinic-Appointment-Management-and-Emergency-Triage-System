using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Models;

namespace ClinicAppointmentSystem.Handlers;

/// <summary>
/// Writes an immutable audit row whenever an admin performs a management action
/// (user activation/deactivation, role change, doctor/department/service CRUD).
///
/// Only handler for AdminActionPerformedEvent — no notification, no SignalR.
/// The audit page already renders UserId = null as "system"; admin actions have
/// a real ActorUserId so the row is attributed to the acting administrator.
/// </summary>
public class AuditLogHandler_AdminAction : IEventHandler<AdminActionPerformedEvent>
{
    private readonly ApplicationDbContext _db;
    public AuditLogHandler_AdminAction(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(AdminActionPerformedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = e.Action,
            Description = e.Description,
            EntityName  = e.EntityName,
            EntityId    = e.EntityId,
            UserId      = e.ActorUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}
