using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using PayLink.Application.Payments;
using PayLink.Domain.Payments;
using PayLink.Infrastructure.Persistence.Configurations;

namespace PayLink.Infrastructure.Persistence;

public sealed class PaymentRepository(PayLinkDbContext db) : IPaymentRepository
{
    public Task<Payment?> GetByReferenceAsync(string reference, CancellationToken ct = default) =>
        WithHistory().SingleOrDefaultAsync(p => p.Reference == reference, ct);

    public Task<Payment?> GetByIdempotencyKeyAsync(long customerUserId, string idempotencyKey, CancellationToken ct = default) =>
        WithHistory().SingleOrDefaultAsync(
            p => p.CustomerUserId == customerUserId && p.IdempotencyKey == idempotencyKey, ct);

    public Task AddAsync(Payment payment, CancellationToken ct = default)
    {
        db.Set<Payment>().Add(payment);
        return Task.CompletedTask;
    }

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        NumberHistory();

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            DetachPayments();
            throw new PaymentConcurrencyException("The payment was changed by someone else.", ex);
        }
        catch (DbUpdateException ex) when (Violates(ex, PaymentStatusHistoryConfiguration.SequenceIndex))
        {
            // Two writers added the same history step: also a concurrent change.
            DetachPayments();
            throw new PaymentConcurrencyException("The payment was changed by someone else.", ex);
        }
        catch (DbUpdateException ex) when (Violates(ex, PaymentConfiguration.IdempotencyIndex))
        {
            DetachPayments();
            throw new DuplicatePaymentException("A payment with this idempotency key already exists.", ex);
        }
    }

    private IQueryable<Payment> WithHistory() =>
        db.Set<Payment>().Include(p => p.History.OrderBy(h => EF.Property<int>(h, "Sequence")));

    private void NumberHistory()
    {
        db.ChangeTracker.DetectChanges();

        foreach (var payment in db.ChangeTracker.Entries<Payment>().Select(e => e.Entity).ToList())
        {
            for (var i = 0; i < payment.History.Count; i++)
            {
                db.Entry(payment.History[i]).Property("Sequence").CurrentValue = i;
            }
        }
    }

    // Detaches only payment data, so other modules' tracked changes are left alone.
    private void DetachPayments()
    {
        var stale = db.ChangeTracker.Entries()
            .Where(e => e.Entity is Payment or PaymentStatusHistory)
            .ToList();

        foreach (var entry in stale)
        {
            entry.State = EntityState.Detached;
        }
    }

    private static bool Violates(DbUpdateException ex, string indexName) =>
        ex.InnerException is SqlException { Number: 2601 or 2627 } sql
        && sql.Message.Contains(indexName, StringComparison.Ordinal);
}