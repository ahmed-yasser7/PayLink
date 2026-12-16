namespace PayLink.Application.Payments;

/// <summary>
/// Thrown when a concurrent modification conflicts with a saved payment's concurrency token.
/// </summary>
public sealed class PaymentConcurrencyException : Exception
{
    public PaymentConcurrencyException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
