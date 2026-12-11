namespace ClinicAppointmentSystem.Models;

/// <summary>
/// Immutable record of every significant action in the system.
/// Written by event handlers (AppointmentBooked, TriageCaseSubmitted, etc.)
/// and readable by Administrators on the activity-log screen.
/// Records are never updated or deleted – append-only.
/// </summary>
public class AuditLog
{
    public int Id { get; set; }

    /// <summary>Short action name, e.g. "AppointmentBooked", "TriageCaseSubmitted".</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>Human-readable description of what happened.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// Name of the entity affected, e.g. "Appointment", "TriageCase".
    /// Allows filtering the log by entity type.
    /// </summary>
    public string? EntityName { get; set; }

    /// <summary>Primary key of the affected entity (as string for flexibility).</summary>
    public string? EntityId { get; set; }

    /// <summary>
    /// Optional JSON snapshot of old values (before the change).
    /// Useful for the admin diff view.
    /// </summary>
    public string? OldValues { get; set; }

    /// <summary>Optional JSON snapshot of new values (after the change).</summary>
    public string? NewValues { get; set; }

    /// <summary>IP address of the request (for security auditing).</summary>
    public string? IpAddress { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // ── Foreign key ───────────────────────────────────────────────────────────

    /// <summary>
    /// The user who triggered the action.
    /// Nullable: system-generated actions (background services) have no user.
    /// </summary>
    public string? UserId { get; set; }
    public ApplicationUser? User { get; set; }
}
