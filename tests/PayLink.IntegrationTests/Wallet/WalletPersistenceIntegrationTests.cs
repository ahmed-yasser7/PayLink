using Microsoft.Extensions.DependencyInjection;

using PayLink.Application.Wallets;
using PayLink.Domain.Common;
using PayLink.Domain.Wallets;
using PayLink.IntegrationTests.Payments;

namespace PayLink.IntegrationTests.Wallets;

public sealed class WalletPersistenceIntegrationTests(PaymentPersistenceFixture fixture)
    : IClassFixture<PaymentPersistenceFixture>
{
    [SqlServerFact]
    public async Task TheSystemWallet_IsSeededByTheMigration()
    {
        await using var scope = fixture.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IWalletRepository>();

        var system = await repository.GetSystemWalletAsync();

        Assert.NotNull(system);
        Assert.Equal(WalletOwnerType.System, system.OwnerType);
    }

    [SqlServerFact]
    public async Task AWalletAndItsLedgerRows_SurviveASaveAndReload()
    {
        long walletId;

        await using (var scope = fixture.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IWalletRepository>();
            var wallet = new Wallet();
            wallet.Credit(Money.Egp(500m), LedgerEntryType.TopUp, "TOP-1");
            wallet.HoldFunds(Money.Egp(100m), "PAY-1");

            await repository.AddAsync(wallet);
            await repository.SaveChangesAsync();
            walletId = wallet.WalletId;
        }

        await using (var scope = fixture.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IWalletRepository>();

            var loaded = await repository.GetAsync(walletId);

            Assert.NotNull(loaded);
            Assert.Equal(Money.Egp(400m), loaded.AvailableBalance);
            Assert.Equal(Money.Egp(100m), loaded.HeldBalance);
            Assert.Equal(3, loaded.Entries.Count);
        }
    }
}