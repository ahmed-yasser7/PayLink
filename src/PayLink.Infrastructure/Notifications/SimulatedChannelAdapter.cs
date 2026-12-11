using Microsoft.Extensions.Logging;

using PayLink.Domain.Notifications;

namespace PayLink.Infrastructure.Notifications;

public abstract class SimulatedChannelAdapter : INotificationChannelAdapter
{
    private readonly ILogger _logger;
    private readonly SimulatedChannelOptions _options;

    protected SimulatedChannelAdapter(ILogger logger, SimulatedChannelOptions options)
    {
        _logger = logger;
        _options = options;
    }

    protected abstract string ChannelName { get; }

    public DeliveryResult Send(Notification notification)
    {
        if (_options.SimulateFailure)
        {
            _logger.LogWarning("{Channel} provider is down (simulated)", ChannelName);
            return new DeliveryResult(false, $"{ChannelName} provider is down (simulated)");
        }

        _logger.LogInformation("{Channel} sent: {Message}", ChannelName, notification.Message);
        return new DeliveryResult(true);
    }
}