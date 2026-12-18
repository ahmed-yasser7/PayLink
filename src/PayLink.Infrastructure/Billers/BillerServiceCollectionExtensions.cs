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

        // NEW (v2): which ElectroCo API version to use. Defaults to v1 when not set.
        var electroVersion = (billers["ElectroCo:ApiVersion"] ?? "v1").ToLowerInvariant();

        services.AddSingleton<IBillerAdapterFactory>(sp =>
            new BillerAdapterFactory(sp.GetServices<BillerAdapterRegistration>()
                .ToDictionary(r => r.Code, r => r.Create(sp), StringComparer.OrdinalIgnoreCase)));

        // CHANGED: this replaces the old one-line electroco registration.
        services.AddBillerAdapter("electroco", _ =>
        {
            var http = new HttpClient { BaseAddress = new Uri(electroUrl) };
            IBillerAdapter adapter = electroVersion switch
            {
                "v1" => new ElectroCoV1Adapter(http, timeout),
                "v2" => new ElectroCoV2Adapter(http, timeout, billers["ElectroCo:SigningSecret"]
                    ?? throw new InvalidOperationException("PayLink:Billers:ElectroCo:SigningSecret is missing")),
                _ => throw new InvalidOperationException($"Unknown ElectroCo ApiVersion '{electroVersion}'")
            };
            return adapter;
        });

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