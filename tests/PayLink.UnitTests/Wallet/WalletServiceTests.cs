using PayLink.Application.Wallets;
using PayLink.Domain.Common;
using PayLink.Domain.Wallets;

namespace PayLink.UnitTests.Wallets;

public class WalletServiceTests
{
    private const long TestWalletId = 1;
    private const long ActorId = 99;

    private readonly FakeWalletRepository _repository = new();
    private readonly WalletService _service;

    public WalletServiceTests()
    {
        _service = new WalletService(_repository);
    }

    private static Money Egp(decimal value) => Money.Egp(value);

    private async Task SeedWalletAsync(decimal balance)
    {
        var wallet = new Wallet { WalletId = TestWalletId };
        wallet.Credit(Egp(balance), LedgerEntryType.TopUp, "TOP-1");
        await _repository.AddAsync(wallet);
    }

    private static HoldRequest HoldOf(decimal total, string reference = "PAY-001") =>
        new(TestWalletId, Egp(total), reference, ActorId);
    private static ReleaseRequest ReleaseOf(string reference = "PAY-001") =>
        new(TestWalletId, reference, "payment failed", ActorId);

    private static CreditRequest TopUpOf(decimal amount, string reference = "TOP-2") =>
        new(TestWalletId, Egp(amount), LedgerEntryType.TopUp, reference, "top-up", ActorId);
    [Fact]
    public async Task GetBalance_ReturnsAvailableAndHeld()
    {
        await SeedWalletAsync(500m);

        var balance = await _service.GetBalanceAsync(TestWalletId);

        Assert.NotNull(balance);
        Assert.Equal(Egp(500m), balance.Available);
        Assert.Equal(Egp(0m), balance.Held);
    }

    [Fact]
    public async Task GetBalance_ForAnUnknownWallet_ReturnsNull()
    {
        var balance = await _service.GetBalanceAsync(404);

        Assert.Null(balance);
    }

    [Fact]
    public async Task HoldFunds_MovesMoneyToHeldAndSaves()
    {
        await SeedWalletAsync(500m);

        var result = await _service.HoldFundsAsync(HoldOf(352.50m));

        Assert.Equal(WalletOperationStatus.Succeeded, result.Status);
        Assert.Equal(2, result.LedgerEntryIds.Count);
        var balance = await _service.GetBalanceAsync(TestWalletId);
        Assert.Equal(Egp(147.50m), balance!.Available);
        Assert.Equal(Egp(352.50m), balance.Held);
        Assert.Equal(1, _repository.SaveCount);
    }

    [Fact]
    public async Task HoldFunds_WithInsufficientFunds_ReturnsAStatusAndChangesNothing()
    {
        await SeedWalletAsync(100m);

        var result = await _service.HoldFundsAsync(HoldOf(352.50m));

        Assert.Equal(WalletOperationStatus.InsufficientFunds, result.Status);
        Assert.False(result.IsSuccess);
        Assert.Empty(result.LedgerEntryIds);
        var balance = await _service.GetBalanceAsync(TestWalletId);
        Assert.Equal(Egp(100m), balance!.Available);
        Assert.Equal(0, _repository.SaveCount);
    }

    [Fact]
    public async Task HoldFunds_ForAnUnknownWallet_ReturnsWalletNotFound()
    {
        var result = await _service.HoldFundsAsync(HoldOf(10m));

        Assert.Equal(WalletOperationStatus.WalletNotFound, result.Status);
    }

    [Fact]
    public async Task HoldFunds_WithAZeroAmount_ReturnsInvalidAmount()
    {
        await SeedWalletAsync(500m);

        var result = await _service.HoldFundsAsync(HoldOf(0m));

        Assert.Equal(WalletOperationStatus.InvalidAmount, result.Status);
    }

    [Fact]
    public async Task HoldFunds_WithTheSameReferenceTwice_ReturnsAlreadyAppliedAndHoldsOnce()
    {
        await SeedWalletAsync(500m);
        await _service.HoldFundsAsync(HoldOf(100m, "PAY-001"));

        var second = await _service.HoldFundsAsync(HoldOf(100m, "PAY-001"));

        Assert.Equal(WalletOperationStatus.AlreadyApplied, second.Status);
        Assert.True(second.IsSuccess);
        Assert.Empty(second.LedgerEntryIds);
        var balance = await _service.GetBalanceAsync(TestWalletId);
        Assert.Equal(Egp(400m), balance!.Available);
        Assert.Equal(Egp(100m), balance.Held);
    }

    [Fact]
    public async Task ReleaseHold_ReturnsTheHeldMoneyToAvailable()
    {
        await SeedWalletAsync(500m);
        await _service.HoldFundsAsync(HoldOf(352.50m));

        var result = await _service.ReleaseHoldAsync(ReleaseOf());

        Assert.Equal(WalletOperationStatus.Succeeded, result.Status);
        Assert.Equal(2, result.LedgerEntryIds.Count);
        var balance = await _service.GetBalanceAsync(TestWalletId);
        Assert.Equal(Egp(500m), balance!.Available);
        Assert.Equal(Egp(0m), balance.Held);
    }

    [Fact]
    public async Task ReleaseHold_WithoutAHold_ReturnsHoldNotFound()
    {
        await SeedWalletAsync(500m);

        var result = await _service.ReleaseHoldAsync(ReleaseOf());

        Assert.Equal(WalletOperationStatus.HoldNotFound, result.Status);
    }

    [Fact]
    public async Task ReleaseHold_ForAnUnknownWallet_ReturnsWalletNotFound()
    {
        var result = await _service.ReleaseHoldAsync(ReleaseOf());

        Assert.Equal(WalletOperationStatus.WalletNotFound, result.Status);
    }

    [Fact]
    public async Task ReleaseHold_Twice_ReturnsAlreadyAppliedAndReleasesOnce()
    {
        await SeedWalletAsync(500m);
        await _service.HoldFundsAsync(HoldOf(100m));
        await _service.ReleaseHoldAsync(ReleaseOf());

        var second = await _service.ReleaseHoldAsync(ReleaseOf());

        Assert.Equal(WalletOperationStatus.AlreadyApplied, second.Status);
        Assert.True(second.IsSuccess);
        Assert.Empty(second.LedgerEntryIds);
        var balance = await _service.GetBalanceAsync(TestWalletId);
        Assert.Equal(Egp(500m), balance!.Available);
    }

    [Fact]
    public async Task ReleaseHold_AfterTheHoldWasCaptured_ReturnsHoldNotFound()
    {
        var wallet = new Wallet { WalletId = TestWalletId };
        wallet.Credit(Egp(500m), LedgerEntryType.TopUp, "TOP-1");
        wallet.HoldFunds(Egp(100m), "PAY-001");
        wallet.SettleHold(Egp(100m), "PAY-001");
        await _repository.AddAsync(wallet);

        var result = await _service.ReleaseHoldAsync(ReleaseOf());

        Assert.Equal(WalletOperationStatus.HoldNotFound, result.Status);
    }

    [Fact]
    public async Task Credit_TopUp_IncreasesAvailableAndSaves()
    {
        await SeedWalletAsync(100m);

        var result = await _service.CreditAsync(TopUpOf(50m));

        Assert.Equal(WalletOperationStatus.Succeeded, result.Status);
        Assert.Single(result.LedgerEntryIds);
        var balance = await _service.GetBalanceAsync(TestWalletId);
        Assert.Equal(Egp(150m), balance!.Available);
        Assert.Equal(1, _repository.SaveCount);
    }

    [Fact]
    public async Task Credit_WithAZeroAmount_ReturnsInvalidAmount()
    {
        await SeedWalletAsync(100m);

        var result = await _service.CreditAsync(TopUpOf(0m));

        Assert.Equal(WalletOperationStatus.InvalidAmount, result.Status);
    }

    [Fact]
    public async Task Credit_ForAnUnknownWallet_ReturnsWalletNotFound()
    {
        var result = await _service.CreditAsync(TopUpOf(50m));

        Assert.Equal(WalletOperationStatus.WalletNotFound, result.Status);
    }

    [Fact]
    public async Task Credit_WithTheSameReferenceTwice_CreditsOnce()
    {
        await SeedWalletAsync(100m);
        await _service.CreditAsync(TopUpOf(50m, "TOP-2"));

        var second = await _service.CreditAsync(TopUpOf(50m, "TOP-2"));

        Assert.Equal(WalletOperationStatus.AlreadyApplied, second.Status);
        Assert.Empty(second.LedgerEntryIds);
        var balance = await _service.GetBalanceAsync(TestWalletId);
        Assert.Equal(Egp(150m), balance!.Available);
    }

    // A repository that keeps wallets in a dictionary instead of a database.
    private class FakeWalletRepository : IWalletRepository
    {
        private readonly Dictionary<long, Wallet> _wallets = new();

        public int SaveCount { get; private set; }

        public Task<Wallet?> GetAsync(long walletId)
        {
            return Task.FromResult(_wallets.GetValueOrDefault(walletId));
        }

        public Task AddAsync(Wallet wallet)
        {
            _wallets[wallet.WalletId] = wallet;
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync()
        {
            SaveCount++;
            return Task.CompletedTask;
        }
    }
}