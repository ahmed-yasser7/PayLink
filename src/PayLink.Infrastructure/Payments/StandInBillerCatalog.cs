using Microsoft.Extensions.Options;

using PayLink.Application.Billers;
using PayLink.Application.Configuration;
using PayLink.Application.Payments;
using PayLink.Domain.Billers;
using PayLink.Domain.Fees;

namespace PayLink.Infrastructure.Payments;

/// <summary>
/// TODO(C): temporary stand-in for the Biller Catalog, which has no implementation yet (decision D3, 18 Dec).
/// Three fixed services, one per live biller, so a payment can run end to end. Registered with TryAdd:
/// when C registers a real IBillerCatalog / IServiceLookupPort, those replace this class with no other change.
/// The promotion comes from configuration (PayLink:Promotion, dates inclusive, Cairo time = UTC+2).
/// </summary>
public sealed class StandInBillerCatalog(IOptionsMonitor<PayLinkOptions> options) : IBillerCatalog, IServiceLookupPort
{
    private static readonly TimeSpan CairoOffset = TimeSpan.FromHours(2);

    private static readonly IReadOnlyList<(BillService Service, string BillerCode)> Services =
    [
        (new BillService { ServiceId = 1, BillerId = 1, ServiceType = ServiceType.Electricity }, "electroco"),
        (new BillService { ServiceId = 2, BillerId = 2, ServiceType = ServiceType.Water }, "aquaco"),
        (new BillService { ServiceId = 3, BillerId = 3, ServiceType = ServiceType.MobileTopUp }, "topupnet")
    ];

    private readonly IOptionsMonitor<PayLinkOptions> _options = options;

    public Task<BillService?> GetServiceAsync(long serviceId, CancellationToken ct = default) =>
        Task.FromResult(Find(serviceId)?.Service);

    public Task<string?> GetBillerCodeAsync(long serviceId, CancellationToken ct = default) =>
        Task.FromResult(Find(serviceId)?.BillerCode);

    public Task<Promotion?> GetPromotionForBillerAsync(long billerId, CancellationToken ct = default)
    {
        var promotion = _options.CurrentValue.Promotion;
        var biller = Services.FirstOrDefault(s => s.Service.BillerId == billerId);
        if (string.IsNullOrWhiteSpace(promotion.BillerCode)
            || promotion.StartDate is null
            || promotion.EndDate is null
            || biller.BillerCode is null
            || !string.Equals(biller.BillerCode, promotion.BillerCode, StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult<Promotion?>(null);
        }

        // Inclusive end date: active until the start of the next day.
        return Task.FromResult<Promotion?>(new Promotion
        {
            BillerId = billerId,
            StartsAt = new DateTimeOffset(promotion.StartDate.Value.ToDateTime(TimeOnly.MinValue), CairoOffset),
            EndsAt = new DateTimeOffset(promotion.EndDate.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), CairoOffset)
        });
    }

    private static (BillService Service, string BillerCode)? Find(long serviceId)
    {
        foreach (var entry in Services)
        {
            if (entry.Service.ServiceId == serviceId)
            {
                return entry;
            }
        }

        return null;
    }
}