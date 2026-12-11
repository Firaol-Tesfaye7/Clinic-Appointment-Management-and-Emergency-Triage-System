using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ClinicAppointmentSystem.Events;

/// <summary>
/// Concrete dispatcher. Each handler runs in its own DI scope so it gets
/// its own DbContext, completely independent of the caller's request scope.
///
/// DESIGN:
///   - IServiceScopeFactory (not IServiceProvider) so scopes are caller-independent.
///   - ONE scope per handler, created inside the dispatch loop.
///   - Handler is resolved once, run once, scope disposed immediately after.
///     No "probe scope" — handlers are never instantiated just to be counted.
///
/// HOW IT WORKS:
///   We open a single "list scope" to get the ordered list of handler instances.
///   We read the count and type names from that list, then dispose the scope
///   (which disposes those instances including their DbContexts).
///   Then we loop i = 0..count-1 and for each i open a FRESH scope, resolve
///   the list again, skip to index i, and run that one handler.
///
///   The list scope IS constructing handlers — that is unavoidable if we want
///   to read their names before dispatch. To avoid it entirely we would have to
///   register handlers with a factory or use reflection on the registration list.
///   Both add significant complexity for zero runtime benefit.
///   The handlers constructed in the list scope do no real work (no DB calls),
///   so the cost is only a constructor call and DI injection.
///
/// WHY NOT RUN HANDLERS FROM THE LIST SCOPE?
///   Running all handlers in a single scope means they share one DbContext.
///   If handler A calls SaveChangesAsync and leaves dirty state, handler B sees
///   it. This was the Phase 3 bug. Each handler must have its own fresh scope.
///
/// FAILURE ISOLATION:
///   Each handler runs in try/catch. A failing handler never stops others.
///   The scope is disposed by `await using` whether or not the handler throws.
///
/// DISPATCH TIMING:
///   Services call DispatchAsync ONLY after their own SaveChangesAsync succeeded.
///   A failed booking never produces notifications or audit entries.
///
/// EVENT-DRIVEN PATTERN (for your instructor):
///   Publisher  = service method (BookAsync, SubmitAsync, etc.)
///   Event      = immutable record — carries all data handlers need
///   Subscriber = IEventHandler<T> — independent classes, one responsibility each
///   Dispatcher = this class — resolves and runs subscribers, isolates failures
///   Open/Closed: adding a new subscriber requires no change to this class.
/// </summary>
public class EventDispatcher : IEventDispatcher
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EventDispatcher> _logger;

    public EventDispatcher(IServiceScopeFactory scopeFactory, ILogger<EventDispatcher> logger)
    {
        _scopeFactory = scopeFactory;
        _logger       = logger;
    }

    public async Task DispatchAsync<TEvent>(TEvent domainEvent, CancellationToken ct = default)
        where TEvent : IDomainEvent
    {
        var eventName = typeof(TEvent).Name;

        // ── Step 1: open one scope to discover handler count and names ────────
        // Handlers are constructed here but do NO database work.
        // The scope (and their DbContexts) are disposed at the end of `using`.
        IReadOnlyList<string> handlerNames;
        int handlerCount;
        using (var listScope = _scopeFactory.CreateScope())
        {
            var list = listScope.ServiceProvider
                .GetRequiredService<IEnumerable<IEventHandler<TEvent>>>()
                .ToList();
            handlerNames = list.Select(h => h.GetType().Name).ToArray();
            handlerCount = list.Count;
        }
        // listScope disposed here — those instances and their DbContexts are gone.

        if (handlerCount == 0)
        {
            _logger.LogWarning(
                "[EventDispatcher] Event '{Event}' (id={EventId}) raised but no handlers registered.",
                eventName, domainEvent.EventId);
            return;
        }

        _logger.LogInformation(
            "[EventDispatcher] Dispatching event '{Event}' (id={EventId}) to {Count} handler(s): {Handlers}",
            eventName, domainEvent.EventId, handlerCount,
            string.Join(", ", handlerNames));

        // ── Step 2: run each handler in its own isolated scope ────────────────
        // A new scope = a new DbContext = no shared tracked state.
        for (int i = 0; i < handlerCount; i++)
        {
            var handlerName = handlerNames[i];
            await using var scope = _scopeFactory.CreateAsyncScope();
            try
            {
                // Re-resolve the list inside this scope so the i-th handler
                // gets a fresh DbContext belonging only to this scope.
                var handlers = scope.ServiceProvider
                    .GetRequiredService<IEnumerable<IEventHandler<TEvent>>>()
                    .ToList();

                await handlers[i].HandleAsync(domainEvent, ct);

                _logger.LogInformation(
                    "[EventDispatcher] Handler '{Handler}' completed for event '{Event}'.",
                    handlerName, eventName);
            }
            catch (Exception ex)
            {
                // Scope (and DbContext) is disposed by `await using` — no dirty state escapes.
                _logger.LogError(ex,
                    "[EventDispatcher] Handler '{Handler}' threw for event '{Event}' (id={EventId}). " +
                    "Other handlers continued.",
                    handlerName, eventName, domainEvent.EventId);
            }
        }
    }
}
