using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Models;
using Microsoft.Extensions.Logging;

namespace ClinicAppointmentSystem.Handlers;

/// <summary>
/// Audit log handlers for the three triage events.
/// One class per event type, registered in EventingExtensions.
/// </summary>

public class AuditLogHandler_TriageCaseSubmitted
    : IEventHandler<TriageCaseSubmittedEvent>
{
    private readonly ApplicationDbContext _db;

    public AuditLogHandler_TriageCaseSubmitted(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(TriageCaseSubmittedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "TriageCaseSubmitted",
            Description = $"{e.SubmittedByName} submitted triage case {e.CaseNumber} " +
                          $"for {e.PatientName} with priority {e.AssignedPriority}. " +
                          $"Chief complaint: {e.ChiefComplaint}.",
            EntityName  = "TriageCase",
            EntityId    = e.CaseId.ToString(),
            UserId      = e.SubmittedByUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

public class AuditLogHandler_TriagePriorityChanged
    : IEventHandler<TriagePriorityChangedEvent>
{
    private readonly ApplicationDbContext _db;

    public AuditLogHandler_TriagePriorityChanged(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(TriagePriorityChangedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "TriagePriorityChanged",
            Description = $"{e.ChangedByName} changed priority of case {e.CaseNumber} " +
                          $"from {e.OldPriority} to {e.NewPriority}. Reason: {e.Reason}.",
            EntityName  = "TriageCase",
            EntityId    = e.CaseId.ToString(),
            UserId      = e.ChangedByUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

public class AuditLogHandler_TriageCaseStatusChanged
    : IEventHandler<TriageCaseStatusChangedEvent>
{
    private readonly ApplicationDbContext _db;

    public AuditLogHandler_TriageCaseStatusChanged(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(TriageCaseStatusChangedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "TriageCaseStatusChanged",
            Description = $"{e.ChangedByName} changed status of case {e.CaseNumber} " +
                          $"({e.PatientName}) from {e.OldStatus} to {e.NewStatus}." +
                          (e.DoctorName != null ? $" Doctor: {e.DoctorName}." : ""),
            EntityName  = "TriageCase",
            EntityId    = e.CaseId.ToString(),
            UserId      = e.ChangedByUserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}
