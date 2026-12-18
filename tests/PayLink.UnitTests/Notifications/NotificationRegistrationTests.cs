using Microsoft.Extensions.DependencyInjection;

using PayLink.Application.Events;
using PayLink.Infrastructure.Notifications;

namespace PayLink.UnitTests.Notifications;

public class NotificationRegistrationTests
{
    [Fact]
    public void AddNotifications_CalledTwice_RegistersThePaymentHandlerOnce()
    {
        var services = new ServiceCollection();

        services.AddNotifications();
        services.AddNotifications();

        var handlerRegistrations = services.Count(
            d => d.ServiceType == typeof(IEventHandler<PaymentStateChanged>));

        Assert.Equal(1, handlerRegistrations);
    }
}