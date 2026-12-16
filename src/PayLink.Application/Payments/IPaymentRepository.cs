using PayLink.Domain.Payments;

namespace PayLink.Application.Payments;

public interface IPaymentRepository
{
    Task<Payment?> GetByReferenceAsync(string reference, CancellationToken ct = default);
    Task<Payment?> GetByIdempotencyKeyAsync(long customerUserId, string idempotencyKey, CancellationToken ct = default);
    Task AddAsync(Payment payment, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}
