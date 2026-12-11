namespace ClinicAppointmentSystem.Events;

/// <summary>
/// The single entry point for raising events.
/// Services call DispatchAsync after a successful database commit.
/// The dispatcher resolves all registered handlers for the event type from DI and
/// runs them in registration order, logging the result of each.
/// </summary>
public interface IEventDispatcher
{
    /// <summary>
    /// Resolves and runs every IEventHandler&lt;TEvent&gt; registered in DI.
    /// A handler failure is caught, logged, and does NOT abort other handlers.
    /// </summary>
    Task DispatchAsync<TEvent>(TEvent domainEvent, CancellationToken ct = default)
        where TEvent : IDomainEvent;
}
