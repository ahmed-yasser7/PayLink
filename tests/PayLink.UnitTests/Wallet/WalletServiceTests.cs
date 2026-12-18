using PayLink.Application.Audit;
using PayLink.Application.Wallets;
using PayLink.Domain.Common;
using PayLink.Domain.Wallets;

namespace PayLink.UnitTests.Wallets;

public class WalletServiceTests
{
    private const long TestWalletId = 1;
    private const long ActorId = 99;
    private const long SystemWalletId = 900;
    private const long AgentWalletId = 2;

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

    private async Task SeedSystemAndAgentWalletsAsync()
    {
        await _repository.AddAsync(new Wallet { WalletId = SystemWalletId, OwnerType = WalletOwnerType.System });
        await _repository.AddAsync(new Wallet { WalletId = AgentWalletId, OwnerType = WalletOwnerType.Agent });
    }

    private static HoldRequest HoldOf(decimal total, string reference = "PAY-001") =>
        new(TestWalletId, Egp(total), reference, ActorId);

    private static ReleaseRequest ReleaseOf(string reference = "PAY-001") =>
        new(TestWalletId, reference, "payment failed", ActorId);

    private static CreditRequest TopUpOf(decimal amount, string reference = "TOP-2") =>
        new(TestWalletId, Egp(amount), LedgerEntryType.TopUp, reference, "top-up", ActorId);

    private static SettleRequest SettleOf(decimal total, decimal fee, long? agentWalletId = null,
        decimal commission = 0m, string reference = "PAY-001") =>
        new(TestWalletId, reference, Egp(total), Egp(fee), agentWalletId, Egp(commission), ActorId);

    private async Task<WalletBalance> BalanceOf(long walletId) =>
        (await _service.GetBalanceAsync(walletId))!;

    // ---------- Balance ----------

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

    // ---------- Hold ----------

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

    // ---------- Release ----------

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

    // ---------- Credit ----------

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

    // ---------- Settle ----------

    [Fact]
    public async Task SettleHold_CapturesTheHoldAndCreditsTheFeeToTheSystemWallet()
    {
        await SeedWalletAsync(500m);
        await SeedSystemAndAgentWalletsAsync();
        await _service.HoldFundsAsync(HoldOf(352.50m));
        var savesBefore = _repository.SaveCount;

        var result = await _service.SettleHoldAsync(SettleOf(352.50m, 2.50m));

        Assert.Equal(WalletOperationStatus.Succeeded, result.Status);
        Assert.Equal(2, result.LedgerEntryIds.Count);
        Assert.Equal(savesBefore + 1, _repository.SaveCount);
        var customer = await BalanceOf(TestWalletId);
        Assert.Equal(Egp(147.50m), customer.Available);
        Assert.Equal(Egp(0m), customer.Held);
        Assert.Equal(Egp(2.50m), (await BalanceOf(SystemWalletId)).Available);
    }

    [Fact]
    public async Task SettleHold_WithAnAgent_PaysTheCommissionOutOfTheFee()
    {
        await SeedWalletAsync(500m);
        await SeedSystemAndAgentWalletsAsync();
        await _service.HoldFundsAsync(HoldOf(352.50m));

        var result = await _service.SettleHoldAsync(SettleOf(352.50m, 2.50m, AgentWalletId, 1.00m));

        Assert.Equal(WalletOperationStatus.Succeeded, result.Status);
        Assert.Equal(4, result.LedgerEntryIds.Count);
        Assert.Equal(Egp(1.00m), (await BalanceOf(AgentWalletId)).Available);
        Assert.Equal(Egp(1.50m), (await BalanceOf(SystemWalletId)).Available);
    }

    [Fact]
    public async Task SettleHold_WithAZeroFee_WritesOnlyTheCapture()
    {
        await SeedWalletAsync(500m);
        await SeedSystemAndAgentWalletsAsync();
        await _service.HoldFundsAsync(HoldOf(350m));

        var result = await _service.SettleHoldAsync(SettleOf(350m, 0m));

        Assert.Equal(WalletOperationStatus.Succeeded, result.Status);
        Assert.Single(result.LedgerEntryIds);
        Assert.Equal(Egp(0m), (await BalanceOf(SystemWalletId)).Available);
    }

    [Fact]
    public async Task SettleHold_WithoutAHold_ReturnsHoldNotFound()
    {
        await SeedWalletAsync(500m);
        await SeedSystemAndAgentWalletsAsync();

        var result = await _service.SettleHoldAsync(SettleOf(352.50m, 2.50m));

        Assert.Equal(WalletOperationStatus.HoldNotFound, result.Status);
    }

    [Fact]
    public async Task SettleHold_WithATotalDifferentFromTheHold_ReturnsInvalidAmountAndChangesNothing()
    {
        await SeedWalletAsync(500m);
        await SeedSystemAndAgentWalletsAsync();
        await _service.HoldFundsAsync(HoldOf(352.50m));
        var savesBefore = _repository.SaveCount;

        var result = await _service.SettleHoldAsync(SettleOf(300m, 2.50m));

        Assert.Equal(WalletOperationStatus.InvalidAmount, result.Status);
        Assert.Equal(Egp(352.50m), (await BalanceOf(TestWalletId)).Held);
        Assert.Equal(savesBefore, _repository.SaveCount);
    }

    [Fact]
    public async Task SettleHold_Twice_ReturnsAlreadyAppliedAndCreditsTheFeeOnce()
    {
        await SeedWalletAsync(500m);
        await SeedSystemAndAgentWalletsAsync();
        await _service.HoldFundsAsync(HoldOf(352.50m));
        await _service.SettleHoldAsync(SettleOf(352.50m, 2.50m));

        var second = await _service.SettleHoldAsync(SettleOf(352.50m, 2.50m));

        Assert.Equal(WalletOperationStatus.AlreadyApplied, second.Status);
        Assert.Empty(second.LedgerEntryIds);
        Assert.Equal(Egp(2.50m), (await BalanceOf(SystemWalletId)).Available);
    }

    [Fact]
    public async Task SettleHold_WithAnUnknownAgentWallet_ChangesNothing()
    {
        await SeedWalletAsync(500m);
        await SeedSystemAndAgentWalletsAsync();
        await _service.HoldFundsAsync(HoldOf(352.50m));

        var result = await _service.SettleHoldAsync(SettleOf(352.50m, 2.50m, agentWalletId: 404, commission: 1.00m));

        Assert.Equal(WalletOperationStatus.WalletNotFound, result.Status);
        Assert.Equal(Egp(352.50m), (await BalanceOf(TestWalletId)).Held);
        Assert.Equal(Egp(0m), (await BalanceOf(SystemWalletId)).Available);
    }

    [Fact]
    public async Task SettleHold_WithACommissionLargerThanTheFee_ReturnsInvalidAmount()
    {
        await SeedWalletAsync(500m);
        await SeedSystemAndAgentWalletsAsync();
        await _service.HoldFundsAsync(HoldOf(352.50m));

        var result = await _service.SettleHoldAsync(SettleOf(352.50m, 2.50m, AgentWalletId, 3.00m));

        Assert.Equal(WalletOperationStatus.InvalidAmount, result.Status);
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

        public Task<Wallet?> GetSystemWalletAsync()
        {
            return Task.FromResult(_wallets.Values.FirstOrDefault(w => w.OwnerType == WalletOwnerType.System));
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
    private sealed class RecordingAuditLog : IAuditLog
    {
        public List<AuditEntry> Entries { get; } = [];
        public void Write(AuditEntry entry) => Entries.Add(entry);
    }

    [Fact]
    public async Task Credit_TopUp_WritesAnAuditEntry()
    {
        await SeedWalletAsync(100m);
        var audit = new RecordingAuditLog();
        var service = new WalletService(_repository, audit);

        await service.CreditAsync(TopUpOf(50m));

        var entry = Assert.Single(audit.Entries);
        Assert.Equal($"user:{ActorId}", entry.Actor);
        Assert.Equal("TopUp", entry.Action);
        Assert.Contains($"wallet:{TestWalletId}", entry.Subject);
    }

    [Fact]
    public async Task Credit_ThatFails_WritesNoAuditEntry()
    {
        await SeedWalletAsync(100m);
        var audit = new RecordingAuditLog();
        var service = new WalletService(_repository, audit);

        await service.CreditAsync(TopUpOf(0m));

        Assert.Empty(audit.Entries);
    }
}