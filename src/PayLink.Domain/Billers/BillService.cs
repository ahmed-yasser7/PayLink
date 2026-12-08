using PayLink.Domain.Fees;

namespace PayLink.Domain.Billers;

public class BillService
{
    public Guid ServiceId { get; init; } = Guid.NewGuid();
    public Guid BillerId { get; init; }
    public ServiceType ServiceType { get; init; }
}