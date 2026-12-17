using PayLink.Domain.Fees;

namespace PayLink.Domain.Billers;

public class BillService
{
    public long ServiceId { get; init; }
    public long BillerId { get; init; }
    public ServiceType ServiceType { get; init; }
}