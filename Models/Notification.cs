namespace ClinicAppointmentSystem.Models;

/// <summary>
/// In-app notification delivered to a specific user.
/// Created by event handlers (e.g. AppointmentBooked, TriageCaseSubmitted).
/// The user sees these in their notification bell in the navbar.
/// </summary>
public class Notification
{
    public int Id { get; set; }

    /// <summary>Short title shown in the notification list.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Full message body.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>Category used for icon/color in the UI.</summary>
    public NotificationType Type { get; set; } = NotificationType.Info;

    /// <summary>False until the user opens/acknowledges the notification.</summary>
    public bool IsRead { get; set; } = false;

    /// <summary>Optional deep-link URL (e.g. "/Appointments/Details/42").</summary>
    public string? ActionUrl { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReadAt { get; set; }

    // ── Foreign key ───────────────────────────────────────────────────────────

    /// <summary>The user this notification is addressed to.</summary>
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;
}

/// <summary>
/// Notification category – drives icon and colour in the UI.
/// </summary>
public enum NotificationType
{
    Info = 0,
    Success = 1,
    Warning = 2,
    Danger = 3      // used for Critical triage alerts
}
