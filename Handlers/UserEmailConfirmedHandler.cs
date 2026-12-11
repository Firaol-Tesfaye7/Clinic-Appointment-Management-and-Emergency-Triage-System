using ClinicAppointmentSystem.Data;
using ClinicAppointmentSystem.Events;
using ClinicAppointmentSystem.Hubs;
using ClinicAppointmentSystem.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;

namespace ClinicAppointmentSystem.Handlers;

/// <summary>
/// Handlers for UserEmailConfirmedEvent — raised after a self-registered patient
/// successfully enters the correct 6-digit verification code.
///
/// Chain (registration order):
///   1. AuditLogHandler_UserEmailConfirmed — audit row
///   2. NotificationHandler_UserEmailConfirmed — welcome notification row
///   3. SignalRHandler_UserEmailConfirmed — live bell push
/// </summary>

/// <summary>Writes an audit row when a user confirms their email.</summary>
public class AuditLogHandler_UserEmailConfirmed
    : IEventHandler<UserEmailConfirmedEvent>
{
    private readonly ApplicationDbContext _db;

    public AuditLogHandler_UserEmailConfirmed(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(UserEmailConfirmedEvent e, CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            Action      = "UserEmailConfirmed",
            Description = $"Email confirmed for {e.FullName} ({e.Email}).",
            EntityName  = "ApplicationUser",
            EntityId    = e.UserId,
            UserId      = e.UserId,
            CreatedAt   = e.OccurredAtUtc
        });
        await _db.SaveChangesAsync(ct);
    }
}

/// <summary>
/// Sends the welcome notification AFTER email verification (not at registration).
/// The welcome explicitly says the account is ready to use.
/// </summary>
public class NotificationHandler_UserEmailConfirmed
    : IEventHandler<UserEmailConfirmedEvent>
{
    private readonly ApplicationDbContext _db;

    public NotificationHandler_UserEmailConfirmed(ApplicationDbContext db) => _db = db;

    public async Task HandleAsync(UserEmailConfirmedEvent e, CancellationToken ct = default)
    {
        _db.Notifications.Add(new Notification
        {
            UserId    = e.UserId,
            Title     = "Welcome to FLIY Clinic!",
            Message   = $"Hello {e.FullName}, your email has been verified and your " +
                        "patient account is ready to use. You can now book appointments.",
            Type      = NotificationType.Success,
            ActionUrl = "/Patient/Book",
            IsRead    = false,
            CreatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);
    }
}

/// <summary>Pushes a live welcome notification to the newly confirmed user.</summary>
public class SignalRHandler_UserEmailConfirmed
    : IEventHandler<UserEmailConfirmedEvent>
{
    private readonly IHubContext<ClinicHub> _hub;

    public SignalRHandler_UserEmailConfirmed(IHubContext<ClinicHub> hub) => _hub = hub;

    public async Task HandleAsync(UserEmailConfirmedEvent e, CancellationToken ct = default)
    {
        await _hub.Clients.Group(ClinicHub.UserGroup(e.UserId)).SendAsync(
            "receiveNotification",
            new
            {
                title   = "Welcome to FLIY Clinic!",
                message = "Your email has been verified. You can now log in.",
                type    = 1,    // Success
                id      = 0,
                url     = "/Patient/Book"
            }, ct);
    }
}
