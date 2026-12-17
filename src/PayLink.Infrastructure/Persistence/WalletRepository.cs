using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

using PayLink.Application.Wallets;
using PayLink.Domain.Wallets;
using PayLink.Infrastructure.Persistence.Configurations;

namespace PayLink.Infrastructure.Persistence;

public sealed class WalletRepository(PayLinkDbContext db) : IWalletRepository
{
    public Task<Wallet?> GetAsync(long walletId) =>
        db.Set<Wallet>().Include(w => w.Entries).SingleOrDefaultAsync(w => w.WalletId == walletId);

    // No Include: settle only adds rows to the SYSTEM wallet, so its history is never needed in memory.
    public Task<Wallet?> GetSystemWalletAsync() =>
        db.Set<Wallet>().SingleOrDefaultAsync(w => w.OwnerType == WalletOwnerType.System);

    public Task AddAsync(Wallet wallet)
    {
        db.Set<Wallet>().Add(wallet);
        return Task.CompletedTask;
    }

    public async Task SaveChangesAsync()
    {
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException ex)
        {
            DetachWallets();
            throw new WalletConcurrencyException("The wallet was changed by someone else.", ex);
        }
        catch (DbUpdateException ex) when (Violates(ex, LedgerEntryConfiguration.ReferenceIndex))
        {
            DetachWallets();
            throw new WalletConcurrencyException("The same ledger entry was written twice.", ex);
        }
    }

    // Detaches only wallet data, so other modules' tracked changes are left alone.
    private void DetachWallets()
    {
        var stale = db.ChangeTracker.Entries()
            .Where(e => e.Entity is Wallet or LedgerEntry)
            .ToList();

        foreach (var entry in stale)
            entry.State = EntityState.Detached;
    }

    private static bool Violates(DbUpdateException ex, string indexName) =>
        ex.InnerException is SqlException { Number: 2601 or 2627 } sql
        && sql.Message.Contains(indexName, StringComparison.Ordinal);
}