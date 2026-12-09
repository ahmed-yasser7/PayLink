namespace PayLink.Domain.Fees;

public class PromotionalZeroFeeStrategy : IFeeCalculationStrategy
{
    public decimal CalculateFee(PricingContext context)
    {
        return 0m;
    }
}