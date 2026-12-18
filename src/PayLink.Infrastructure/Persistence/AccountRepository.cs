using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using PayLink.Application.Accounts;
using PayLink.Domain.Accounts;
using PayLink.Domain.Wallets;
using PayLink.Infrastructure.Persistence.Configurations;

namespace PayLink.Infrastructure.Persistence;

public sealed class AccountRepository(PayLinkDbContext db) : IAccountRepository
{
    public Task<UserAccount?> GetAsync(long userId, CancellationToken ct = default) =>
        db.Set<UserAccount>().Include(a => a.CustomerProfile).SingleOrDefaultAsync(a => a.UserId == userId, ct);

    public Task<bool> PhoneExistsAsync(string phone, CancellationToken ct = default) =>
        db.Set<UserAccount>().AnyAsync(a => a.Phone == phone, ct);

    // AddAsync (not Add) so the HiLo generator can fetch a new block of ids from the database.
    public async Task AddAsync(UserAccount account, CancellationToken ct = default) =>
        await db.Set<UserAccount>().AddAsync(account, ct);

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (Violates(ex, UserAccountConfiguration.PhoneIndex))
        {
            DetachRegistration();
            throw new DuplicatePhoneException("The phone number is already registered.", ex);
        }
    }

    // Drops the failed registration (account, profile and the new wallet) so the context can be reused.
    private void DetachRegistration()
    {
        var stale = db.ChangeTracker.Entries()
            .Where(e => e.Entity is UserAccount or CustomerProfile ||
                        (e.Entity is Wallet && e.State == EntityState.Added))
            .ToList();

        foreach (var entry in stale)
            entry.State = EntityState.Detached;
    }

    private static bool Violates(DbUpdateException ex, string indexName) =>
        ex.InnerException is SqlException { Number: 2601 or 2627 } sql
        && sql.Message.Contains(indexName, StringComparison.Ordinal);
}