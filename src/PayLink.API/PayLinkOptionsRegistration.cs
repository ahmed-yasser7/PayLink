using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

using PayLink.Application.Configuration;

namespace PayLink.API;

public static class PayLinkOptionsRegistration
{
    /// <summary>
    /// Binds the "PayLink" section of appsettings.json to PayLinkOptions and validates it at startup,
    /// so a bad value (for example 40 instead of 0.40) stops the app instead of charging wrong fees.
    /// </summary>
    public static IServiceCollection AddPayLinkOptions(this IServiceCollection services, IConfiguration config)
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<PayLinkOptions>, PayLinkOptionsValidator>());
        services.AddOptions<PayLinkOptions>()
            .Bind(config.GetSection(PayLinkOptions.SectionName))
            .ValidateOnStart();

        return services;
    }
}