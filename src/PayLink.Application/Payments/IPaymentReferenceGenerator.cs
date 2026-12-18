namespace PayLink.Application.Payments;

/// <summary>
/// Creates PayLink's unique payment reference. The reference identifies the payment everywhere:
/// the wallet hold, the biller request (as the biller's idempotency key), callbacks and reconciliation.
/// A port so tests get predictable references.
/// </summary>
public interface IPaymentReferenceGenerator
{
    string NewReference();
}