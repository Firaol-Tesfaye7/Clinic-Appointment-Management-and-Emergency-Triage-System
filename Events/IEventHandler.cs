namespace ClinicAppointmentSystem.Events;

/// <summary>
/// One handler for one specific event type.
/// Implement this interface to subscribe to TEvent.
///
/// Rules:
///   - Handlers must NOT throw — they must catch and log their own exceptions.
///   - Handlers run AFTER the database transaction commits (see EventDispatcher).
///   - Handlers are resolved from DI, so they can inject DbContext, UserManager, etc.
///   - Each handler has one responsibility (audit log, notification, flag, etc.).
/// </summary>
public interface IEventHandler<in TEvent> where TEvent : IDomainEvent
{
    Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken = default);
}
