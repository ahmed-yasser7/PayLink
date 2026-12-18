using Microsoft.Extensions.DependencyInjection;

using PayLink.Application.Fraud;
using PayLink.Application.Notifications;

namespace PayLink.Infrastructure.Accounts;

public static class AccountsServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Accounts implementations of the verification-level and customer-contact ports.
    /// Plain Add (not TryAdd): the last registration wins, so these replace the stand-ins that
    /// AddFraudChain and AddNotifications register with TryAdd, whichever is called first.
    /// Requires AddPersistence.
    /// </summary>
    public static IServiceCollection AddAccounts(this IServiceCollection services)
    {
        services.AddScoped<IVerificationLevelPort, AccountVerificationLevelPort>();
        services.AddSingleton<ICustomerContactPort, AccountCustomerContactPort>();
        return services;
    }
}