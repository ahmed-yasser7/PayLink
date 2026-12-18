using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

using PayLink.Application.Configuration;
using PayLink.Application.Fraud;
namespace PayLink.Infrastructure.Fraud;

public static class FraudServiceCollectionExtensions
{
    /// <summary>
    /// Registers the fraud chain (IFraudRule = the first rule). Each port gets a temporary stand-in through TryAdd,
    /// so a real implementation registered before OR after this call replaces the stand-in without deleting it.
    /// Requires IOptionsMonitor&lt;PayLinkOptions&gt; to be registered already.
    /// </summary>
    public static IServiceCollection AddFraudChain(this IServiceCollection services)
    {
        // Notifications are registered once, by Program.cs (AddNotifications). Registering them here too
        // added the payment handler twice: every event sent two SMS and two push messages (D5, 18 Dec).
        services.TryAddScoped<IAccountBlockPort, StandInAccountBlockPort>();
        services.TryAddScoped<IVerificationLevelPort, StandInVerificationLevelPort>();
        services.TryAddScoped<IServiceStatusPort, StandInServiceStatusPort>();
        services.TryAddScoped<IPaymentHistoryPort, StandInPaymentHistoryPort>();

        services.AddScoped<IFraudRule>(sp => FraudChainFactory.Create(
            sp.GetRequiredService<IAccountBlockPort>(),
            sp.GetRequiredService<IVerificationLevelPort>(),
            sp.GetRequiredService<IServiceStatusPort>(),
            sp.GetRequiredService<IPaymentHistoryPort>(),
            sp.GetRequiredService<IOptionsMonitor<PayLinkOptions>>()));

        return services;
    }
}