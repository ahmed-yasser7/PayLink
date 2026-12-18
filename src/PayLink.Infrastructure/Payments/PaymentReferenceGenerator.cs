using PayLink.Application.Payments;

namespace PayLink.Infrastructure.Payments;

/// <summary>
/// PayLink payment references such as "PL-3F9A1C07B2E4". 12 hex characters from a new Guid are random enough
/// for our volume; the database has a unique index on the reference as the final guard.
/// </summary>
public sealed class PaymentReferenceGenerator : IPaymentReferenceGenerator
{
    public string NewReference() => "PL-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
}