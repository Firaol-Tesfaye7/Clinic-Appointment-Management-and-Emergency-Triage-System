using ClinicAppointmentSystem.Models;

namespace ClinicAppointmentSystem.Events;

// ═══════════════════════════════════════════════════════════════════════════════
// TRIAGE NURSE WORKFLOW EVENTS
//
// These events cover the Receptionist → Nurse → Doctor triage assignment flow.
// Each is dispatched AFTER SaveChangesAsync so handlers can run safely.
// Payloads carry minimal patient data — no clinical details in the event itself.
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Raised when a receptionist assigns a triage case to a Triage Nurse.
/// Notifies the assigned nurse (notification + SignalR) and confirms to the receptionist.
/// </summary>
public record NurseAssignedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int CaseId { get; init; }
    public required string CaseNumber { get; init; }
    public required string PatientName { get; init; }  // display name only
    public required int NurseProfileId { get; init; }
    public required string NurseUserId { get; init; }
    public required string NurseName { get; init; }
    public required string AssignedByUserId { get; init; }
    public required string AssignedByName { get; init; }
}

/// <summary>
/// Raised when a nurse accepts an assigned case.
/// Notifies receptionists and sets the case into the WithNurse status.
/// </summary>
public record NurseAcceptedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int CaseId { get; init; }
    public required string CaseNumber { get; init; }
    public required string PatientName { get; init; }
    public required int NurseProfileId { get; init; }
    public required string NurseUserId { get; init; }
    public required string NurseName { get; init; }
}

/// <summary>
/// Raised when a nurse changes their availability status (Available/Busy/Unavailable).
/// Pushed to receptionists via SignalR so the assignment panel updates in real time.
/// </summary>
public record NurseAvailabilityChangedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int NurseProfileId { get; init; }
    public required string NurseUserId { get; init; }
    public required string NurseName { get; init; }
    public required NurseAvailabilityStatus OldStatus { get; init; }
    public required NurseAvailabilityStatus NewStatus { get; init; }
    public required string ChangedByUserId { get; init; }
    public required string ChangedByName { get; init; }
}

/// <summary>
/// Raised when a nurse completes the triage assessment and the case moves
/// to the doctor queue (AwaitingDoctor). Notifies doctors and receptionists.
/// </summary>
public record NurseAssessmentCompletedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int CaseId { get; init; }
    public required string CaseNumber { get; init; }
    public required string PatientName { get; init; }
    public required int NurseProfileId { get; init; }
    public required string NurseUserId { get; init; }
    public required string NurseName { get; init; }
    public required TriagePriority AssignedPriority { get; init; }
    public bool IsCritical => AssignedPriority == TriagePriority.Critical;
}

/// <summary>
/// Raised when a receptionist reassigns a case from one nurse to another
/// (or releases a case back to the unassigned pool).
/// Requires a reason; recorded in the audit log.
/// </summary>
public record NurseAssignmentReassignedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int CaseId { get; init; }
    public required string CaseNumber { get; init; }
    public required string PatientName { get; init; }
    public required string Reason { get; init; }
    public required string ReassignedByUserId { get; init; }
    public required string ReassignedByName { get; init; }

    /// <summary>Nurse the case was taken FROM (null if it was in the pool).</summary>
    public int? FromNurseProfileId { get; init; }
    public string? FromNurseName { get; init; }

    /// <summary>Nurse the case is being assigned TO (null if released to pool).</summary>
    public int? ToNurseProfileId { get; init; }
    public string? ToNurseName { get; init; }
}

// ═══════════════════════════════════════════════════════════════════════════════
// SHIFT MANAGEMENT EVENTS
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Raised when a nurse starts/confirms their shift.
/// Notifies receptionists so the nurse appears in the available list.
/// </summary>
public record NurseShiftStartedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int NurseProfileId { get; init; }
    public required string NurseUserId { get; init; }
    public required string NurseName { get; init; }
    public required DateTime ExpectedStartTime { get; init; }
    public required DateTime ExpectedEndTime { get; init; }
    public required DateTime ActualStartTime { get; init; }
    public required string StartedByUserId { get; init; }
    public required string StartedByName { get; init; }
}

/// <summary>
/// Raised when a nurse ends their shift.
/// Notifies receptionists so the nurse is removed from the available list.
/// Includes information about any unfinished assignments that require handover.
/// </summary>
public record NurseShiftEndedEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;

    public required int NurseProfileId { get; init; }
    public required string NurseUserId { get; init; }
    public required string NurseName { get; init; }
    public required DateTime ActualEndTime { get; init; }

    /// <summary>Number of unfinished assignments at shift end (0 if clean handover).</summary>
    public required int UnfinishedAssignmentCount { get; init; }

    /// <summary>True when handover notes were recorded.</summary>
    public bool HasHandoverNotes { get; init; }

    /// <summary>Nurse the assignments were handed over to (null if none or not needed).</summary>
    public int? HandoverToNurseProfileId { get; init; }
    public string? HandoverToNurseName { get; init; }

    public required string EndedByUserId { get; init; }
    public required string EndedByName { get; init; }
}
