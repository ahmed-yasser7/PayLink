using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using PayLink.Application.Events;
using PayLink.Infrastructure.Notifications;

namespace PayLink.UnitTests.Notifications;

public class NotificationRegistrationTests
{
    [Fact]
    public void AddNotifications_RegistersThePublisherAndThePaymentHandler()
    {
        var services = new ServiceCollection();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));

        services.AddNotifications();
        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetService<IEventPublisher>());
        Assert.Single(provider.GetServices<IEventHandler<PaymentStateChanged>>());
    }
}