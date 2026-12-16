namespace PayLink.Application.Payments;

/// <summary>
/// Thrown when inserting a payment violates the (CustomerUserId, IdempotencyKey) uniqueness constraint.
/// </summary>
public sealed class DuplicatePaymentException : Exception
{
    public DuplicatePaymentException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
