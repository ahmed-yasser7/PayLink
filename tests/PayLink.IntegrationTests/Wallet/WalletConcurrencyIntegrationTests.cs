using Microsoft.Extensions.DependencyInjection;

using PayLink.Application.Wallets;
using PayLink.Domain.Common;
using PayLink.Domain.Wallets;
using PayLink.IntegrationTests.Payments;

namespace PayLink.IntegrationTests.Wallets;

public sealed class WalletConcurrencyIntegrationTests(PaymentPersistenceFixture fixture)
    : IClassFixture<PaymentPersistenceFixture>
{
    [SqlServerFact]
    public async Task TwoConnectionsChangingTheSameWallet_SecondSaveThrowsWalletConcurrencyException()
    {
        var walletId = await CreateWalletWithAsync(500m);

        await using var scopeA = fixture.CreateScope();
        await using var scopeB = fixture.CreateScope();
        var repositoryA = scopeA.ServiceProvider.GetRequiredService<IWalletRepository>();
        var repositoryB = scopeB.ServiceProvider.GetRequiredService<IWalletRepository>();

        var walletA = await repositoryA.GetAsync(walletId);
        var walletB = await repositoryB.GetAsync(walletId);
        walletA!.HoldFunds(Money.Egp(100m), "PAY-A");
        walletB!.HoldFunds(Money.Egp(100m), "PAY-B");

        await repositoryA.SaveChangesAsync();

        await Assert.ThrowsAsync<WalletConcurrencyException>(() => repositoryB.SaveChangesAsync());
    }

    // Hard case #4: two payments at the same moment, the balance covers only one.
    [SqlServerFact]
    public async Task TwoHoldsAtTheSameMoment_OneSucceedsAndTheOtherGetsInsufficientFunds()
    {
        var walletId = await CreateWalletWithAsync(500m);

        await using var scopeA = fixture.CreateScope();
        await using var scopeB = fixture.CreateScope();
        var serviceA = scopeA.ServiceProvider.GetRequiredService<IWalletService>();
        var serviceB = scopeB.ServiceProvider.GetRequiredService<IWalletService>();

        var results = await Task.WhenAll(
            serviceA.HoldFundsAsync(new HoldRequest(walletId, Money.Egp(352.50m), "PAY-A", 1)),
            serviceB.HoldFundsAsync(new HoldRequest(walletId, Money.Egp(352.50m), "PAY-B", 1)));

        Assert.Single(results, r => r.Status == WalletOperationStatus.Succeeded);
        Assert.Single(results, r => r.Status == WalletOperationStatus.InsufficientFunds);

        await using var check = fixture.CreateScope();
        var balance = await check.ServiceProvider.GetRequiredService<IWalletService>().GetBalanceAsync(walletId);
        Assert.Equal(Money.Egp(147.50m), balance!.Available);
        Assert.Equal(Money.Egp(352.50m), balance.Held);
    }

    private async Task<long> CreateWalletWithAsync(decimal amount)
    {
        await using var scope = fixture.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IWalletRepository>();
        var wallet = new Wallet();
        wallet.Credit(Money.Egp(amount), LedgerEntryType.TopUp, $"TOP-{Guid.NewGuid():N}");
        await repository.AddAsync(wallet);
        await repository.SaveChangesAsync();
        return wallet.WalletId;
    }
}