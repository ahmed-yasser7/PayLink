namespace PayLink.Domain.Fees;

public record PricingContext(decimal BillAmount, ServiceType ServiceType);