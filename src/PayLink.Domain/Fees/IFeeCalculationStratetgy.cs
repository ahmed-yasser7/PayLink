namespace PayLink.Domain.Fees;

public interface IFeeCalculationStrategy
{
    decimal CalculateFee(PricingContext context);
}