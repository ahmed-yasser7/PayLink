using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

using PayLink.Application.Billers;
using PayLink.Application.Configuration;
using PayLink.Application.Fees;
using PayLink.Application.Payments;
using PayLink.Domain.Fees;

namespace PayLink.Infrastructure.Payments;

public static class PaymentServiceCollectionExtensions
{
    /// <summary>
    /// Registers Payment Processing: PayBillService, BillInquiryService and the reference generator, plus
    /// the fee calculator and a stand-in catalog. Stand-ins use TryAdd, so a real implementation registered
    /// before OR after this call wins. Requires AddPayLinkOptions, AddPersistence, AddFraudChain and AddBillerAdapters.
    /// </summary>
    public static IServiceCollection AddPaymentProcessing(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IPaymentReferenceGenerator, PaymentReferenceGenerator>();

        // TODO(C): stand-in catalog until the Biller Catalog module registers its own (decision D3).
        services.TryAddSingleton<StandInBillerCatalog>();
        services.TryAddSingleton<IBillerCatalog>(sp => sp.GetRequiredService<StandInBillerCatalog>());
        services.TryAddSingleton<IServiceLookupPort>(sp => sp.GetRequiredService<StandInBillerCatalog>());

        // Fees (C's Strategy pattern), fed from the validated PayLink configuration (decision D4).
        services.TryAddSingleton(sp => FeeOptionsFrom(sp.GetRequiredService<IOptions<PayLinkOptions>>().Value));
        services.TryAddSingleton(sp => new PricingStrategyFactory(sp.GetRequiredService<FeeOptions>()));
        services.TryAddScoped<IFeeCalculator>(sp => new FeeCalculator(
            sp.GetRequiredService<IBillerCatalog>(),
            sp.GetRequiredService<PricingStrategyFactory>(),
            sp.GetRequiredService<FeeOptions>()));

        services.TryAddScoped<PayBillService>();
        services.TryAddScoped<BillInquiryService>();

        return services;
    }

    /// <summary>
    /// C's FeeOptions has the numbers as code defaults; here every value comes from appsettings instead.
    /// Known gaps (decision D4): one flat fee for electricity AND water, only two internet tiers,
    /// values read once at startup.
    /// </summary>
    internal static FeeOptions FeeOptionsFrom(PayLinkOptions options)
    {
        var tiers = options.Fees.InternetTiers;
        if (tiers.Count < 2 || tiers[0].UpToEgp is null)
        {
            throw new InvalidOperationException("PayLink:Fees:InternetTiers needs a first tier with UpToEgp and a last tier.");
        }

        return new FeeOptions
        {
            FlatFee = options.Fees.ElectricityFixedEgp,
            TopUpRate = options.Fees.MobileTopUpRate,
            TopUpMinimum = options.Fees.MobileTopUpMinimumEgp,
            InternetThreshold = tiers[0].UpToEgp!.Value,
            InternetLowFee = tiers[0].FeeEgp,
            InternetHighFee = tiers[^1].FeeEgp,
            AgentCommissionRate = options.Commission.AgentRate
        };
    }
}