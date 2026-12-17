using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using PayLink.Application.Events;

namespace PayLink.Infrastructure.Messaging;

public class InProcessEventPublisher : IEventPublisher
{
    private readonly IServiceProvider _services;
    private readonly ILogger<InProcessEventPublisher> _logger;

    public InProcessEventPublisher(IServiceProvider services, ILogger<InProcessEventPublisher> logger)
    {
        _services = services;
        _logger = logger;
    }

    public async Task PublishAsync<TEvent>(TEvent domainEvent, CancellationToken ct = default)
        where TEvent : IDomainEvent
    {
        foreach (var handler in _services.GetServices<IEventHandler<TEvent>>())
        {
            try
            {
                await handler.HandleAsync(domainEvent, ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Handler {Handler} failed for event {EventId}",
                    handler.GetType().Name, domainEvent.EventId);
            }
        }
    }
}