using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using PayLink.Application.Events;
using PayLink.Application.Notifications;
using PayLink.Infrastructure.Messaging;

namespace PayLink.Infrastructure.Notifications;

public static class NotificationServiceCollectionExtensions
{
    private const int MaxRetries = 3;

    public static IServiceCollection AddNotifications(this IServiceCollection services)
    {
        services.TryAddSingleton<SimulatedChannelOptions>();
        services.TryAddSingleton<SmsAdapter>();
        services.TryAddSingleton<PushAdapter>();
        services.TryAddSingleton<ICustomerContactPort, StandInCustomerContactPort>();

        // TryAddEnumerable: calling AddNotifications twice must not register the handler twice
        // (that would send every SMS and push message twice).
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IEventHandler<PaymentStateChanged>, PaymentNotificationHandler>(
            sp => new PaymentNotificationHandler(
                new NotificationSender(sp.GetRequiredService<SmsAdapter>(), MaxRetries),
                new NotificationSender(sp.GetRequiredService<PushAdapter>(), MaxRetries),
                sp.GetRequiredService<ICustomerContactPort>())));

        services.TryAddSingleton<IEventPublisher, InProcessEventPublisher>();

        return services;
    }
}