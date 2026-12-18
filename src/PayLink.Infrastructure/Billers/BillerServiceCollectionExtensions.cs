using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using PayLink.Application.Billers;
using PayLink.Infrastructure.Billers.AquaCo;
using PayLink.Infrastructure.Billers.ElectroCo;
using PayLink.Infrastructure.Billers.TopUpNet;

namespace PayLink.Infrastructure.Billers;

public static class BillerServiceCollectionExtensions
{
    public static IServiceCollection AddBillerAdapters(this IServiceCollection services, IConfiguration config)
    {
        var billers = config.GetSection("PayLink:Billers");

        if (!int.TryParse(billers["LiveBillerTimeoutSeconds"], out var timeoutSeconds))
            throw new InvalidOperationException("PayLink:Billers:LiveBillerTimeoutSeconds is missing or not a number");
        var timeout = TimeSpan.FromSeconds(timeoutSeconds);

        var electroUrl = billers["ElectroCo:BaseUrl"]
            ?? throw new InvalidOperationException("PayLink:Billers:ElectroCo:BaseUrl is missing");
        var aquaUrl = billers["AquaCo:BaseUrl"]
            ?? throw new InvalidOperationException("PayLink:Billers:AquaCo:BaseUrl is missing");
        var topUpUrl = billers["TopUpNet:BaseUrl"]
            ?? throw new InvalidOperationException("PayLink:Billers:TopUpNet:BaseUrl is missing");
        var topUpCallbackUrl = billers["TopUpNet:CallbackUrl"]
            ?? throw new InvalidOperationException("PayLink:Billers:TopUpNet:CallbackUrl is missing");

        services.AddSingleton<IBillerAdapterFactory>(sp =>
            new BillerAdapterFactory(sp.GetServices<BillerAdapterRegistration>()
                .ToDictionary(r => r.Code, r => r.Create(sp), StringComparer.OrdinalIgnoreCase)));

        services.AddBillerAdapter("electroco", _ => new ElectroCoV1Adapter(new HttpClient { BaseAddress = new Uri(electroUrl) }, timeout));
        services.AddBillerAdapter("aquaco", _ => new AquaCoAdapter(new HttpClient { BaseAddress = new Uri(aquaUrl) }, timeout));
        services.AddBillerAdapter("topupnet", _ => new TopUpNetAdapter(new HttpClient { BaseAddress = new Uri(topUpUrl) }, timeout, topUpCallbackUrl));
        return services;
    }
        /// <summary>Registers one biller. This is the only thing a new biller adds, besides its adapter class and config.</summary>
    public static IServiceCollection AddBillerAdapter(this IServiceCollection services, string code, Func<IServiceProvider, IBillerAdapter> create)
    {
        services.AddSingleton(new BillerAdapterRegistration(code, create));
        return services;
    }
}
public sealed record BillerAdapterRegistration(string Code, Func<IServiceProvider, IBillerAdapter> Create);