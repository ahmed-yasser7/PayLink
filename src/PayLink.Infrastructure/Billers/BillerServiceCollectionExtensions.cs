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

        services.AddSingleton<IBillerAdapterFactory>(_ =>
            new BillerAdapterFactory(new Dictionary<string, IBillerAdapter>
            {
                ["electroco"] = new ElectroCoV1Adapter(new HttpClient { BaseAddress = new Uri(electroUrl) }, timeout),
                ["aquaco"] = new AquaCoAdapter(new HttpClient { BaseAddress = new Uri(aquaUrl) }, timeout),
                ["topupnet"] = new TopUpNetAdapter(new HttpClient { BaseAddress = new Uri(topUpUrl) }, timeout, topUpCallbackUrl)
            }));
        return services;
    }
}