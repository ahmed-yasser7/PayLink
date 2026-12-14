using PayLink.Domain.Common;

namespace PayLink.Application.Fees;

public interface IFeeCalculator
{
    Task<Money> CalculateFeeAsync(long serviceId, Money billAmount, DateTimeOffset at, CancellationToken ct = default);

    Money CalculateAgentCommission(Money fee);
}