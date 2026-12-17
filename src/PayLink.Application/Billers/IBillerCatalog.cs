using PayLink.Domain.Billers;

namespace PayLink.Application.Billers;

public interface IBillerCatalog
{
    Task<BillService?> GetServiceAsync(long serviceId, CancellationToken ct = default);

    Task<Promotion?> GetPromotionForBillerAsync(long billerId, CancellationToken ct = default);
}