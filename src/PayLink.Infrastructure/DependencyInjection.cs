using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using PayLink.Application.Accounts;
using PayLink.Application.Payments;
using PayLink.Application.Wallets;
using PayLink.Infrastructure.Payments;
using PayLink.Infrastructure.Persistence;


namespace PayLink.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<PayLinkDbContext>(o =>
            o.UseSqlServer(config.GetConnectionString("Default"),
                sql => sql.EnableRetryOnFailure()));
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IPaymentResolver, PaymentResolver>();
        services.AddScoped<IWalletRepository, WalletRepository>();
        services.AddScoped<IWalletService, WalletService>();
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<ICustomerRegistrationService, CustomerRegistrationService>();
        return services;
    }
}