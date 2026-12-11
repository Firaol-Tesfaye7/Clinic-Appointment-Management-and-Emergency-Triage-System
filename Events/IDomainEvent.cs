namespace ClinicAppointmentSystem.Events;

/// <summary>
/// Base contract for every domain event in the system.
///
/// WHY THIS DESIGN IS EVENT-DRIVEN (for your instructor):
///
///   Publisher  — A service method (AppointmentService.BookAsync, etc.) raises an event
///                by calling IEventDispatcher.DispatchAsync(event). The service knows
///                nothing about who will handle the event or how many handlers exist.
///
///   Event      — A plain C# record that carries the data about what just happened
///                (appointment id, patient name, etc.). It is immutable and serialisable.
///
///   Subscriber — Each IEventHandler<T> is an independent class that reacts to one event
///                type. Adding a new behaviour (e.g. send an SMS in Phase 7) only requires
///                a new handler class — no changes to the service or dispatcher.
///
///   Loose coupling — The service depends only on IEventDispatcher. Handlers depend only
///                    on the event type. The service and handlers never reference each other.
///
///   This matches the Publisher-Subscriber (Pub-Sub) pattern and demonstrates the
///   Open/Closed Principle: adding new reactions to existing events requires no changes
///   to existing code.
/// </summary>
public interface IDomainEvent
{
    /// <summary>Unique identifier for this specific event occurrence (for tracing).</summary>
    Guid EventId { get; }

    /// <summary>UTC timestamp when the event was raised.</summary>
    DateTime OccurredAtUtc { get; }
}
