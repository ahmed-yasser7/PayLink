using PayLink.Application.Wallets;
using PayLink.Domain.Wallets;

namespace PayLink.UnitTests.Wallets;

public class WalletServiceTests
{
    private readonly FakeWalletRepository _repository = new();
    private readonly WalletService _service;

    public WalletServiceTests()
    {
        _service = new WalletService(_repository);
    }

    [Fact]
    public async Task CreateWallet_StartsWithAZeroBalance()
    {
        var walletId = await _service.CreateWalletAsync(Guid.NewGuid());

        var balance = await _service.GetBalanceAsync(walletId);

        Assert.Equal(0m, balance.Available);
        Assert.Equal(0m, balance.Held);
    }

    [Fact]
    public async Task TopUp_IncreasesTheBalanceAndSaves()
    {
        var walletId = await _service.CreateWalletAsync(Guid.NewGuid());
        var savesBefore = _repository.SaveCount;

        await _service.TopUpAsync(walletId, 500m, "TOP-1");

        var balance = await _service.GetBalanceAsync(walletId);
        Assert.Equal(500m, balance.Available);
        Assert.True(_repository.SaveCount > savesBefore);
    }

    [Fact]
    public async Task TopUp_ForAnUnknownWallet_Throws()
    {
        await Assert.ThrowsAsync<WalletNotFoundException>(
            () => _service.TopUpAsync(Guid.NewGuid(), 100m, "TOP-1"));
    }

    // A fake repository that keeps wallets in a dictionary instead of a database.
    private class FakeWalletRepository : IWalletRepository
    {
        private readonly Dictionary<Guid, Wallet> _wallets = new();

        public int SaveCount { get; private set; }

        public Task<Wallet?> GetAsync(Guid walletId)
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