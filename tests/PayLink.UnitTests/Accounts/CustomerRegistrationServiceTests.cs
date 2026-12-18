using PayLink.Application.Accounts;
using PayLink.Application.Wallets;
using PayLink.Domain.Accounts;
using PayLink.Domain.Wallets;

namespace PayLink.UnitTests.Accounts;

public class CustomerRegistrationServiceTests
{
    private readonly FakeAccountRepository _accounts = new();
    private readonly FakeWalletRepository _wallets = new();
    private readonly CustomerRegistrationService _service;

    public CustomerRegistrationServiceTests()
    {
        _service = new CustomerRegistrationService(_accounts, _wallets, TimeProvider.System);
    }

    [Fact]
    public async Task Register_ValidDetails_CreatesBasicCustomerAndTheirWalletInOneSave()
    {
        var result = await _service.RegisterAsync(new RegisterCustomerCommand("Mona Adel", "01012345678", null));

        Assert.Equal(RegistrationStatus.Registered, result.Status);
        Assert.Equal(VerificationLevel.Basic, result.VerificationLevel);

        var account = Assert.Single(_accounts.Added);
        Assert.Equal(account.UserId, result.UserId);
        Assert.Equal(VerificationLevel.Basic, account.CustomerProfile!.VerificationLevel);

        var wallet = Assert.Single(_wallets.Added);
        Assert.Equal(account.UserId, wallet.OwnerAccountId);
        Assert.Equal(WalletOwnerType.Customer, wallet.OwnerType);

        Assert.Equal(1, _accounts.SaveCount);
    }

    [Fact]
    public async Task Register_PhoneAlreadyRegistered_ReturnsPhoneTakenAndCreatesNothing()
    {
        _accounts.ExistingPhones.Add("+201012345678");

        var result = await _service.RegisterAsync(new RegisterCustomerCommand("Mona", "+20 101 234 5678", null));

        Assert.Equal(RegistrationStatus.PhoneTaken, result.Status);
        Assert.Empty(_accounts.Added);
        Assert.Empty(_wallets.Added);
        Assert.Equal(0, _accounts.SaveCount);
    }

    [Fact]
    public async Task Register_SamePhoneRegisteredAtTheSameMoment_ReturnsPhoneTaken()
    {
        _accounts.ThrowDuplicateOnSave = true;

        var result = await _service.RegisterAsync(new RegisterCustomerCommand("Mona", "01012345678", null));

        Assert.Equal(RegistrationStatus.PhoneTaken, result.Status);
        Assert.Null(result.UserId);
    }

    [Fact]
    public async Task Register_InvalidPhone_ReturnsInvalidWithReadableMessageAndCreatesNothing()
    {
        var result = await _service.RegisterAsync(new RegisterCustomerCommand("Mona", "12345", null));

        Assert.Equal(RegistrationStatus.Invalid, result.Status);
        Assert.Equal("Phone must be an Egyptian mobile number, e.g. 01012345678.", result.Error);
        Assert.Empty(_accounts.Added);
        Assert.Empty(_wallets.Added);
    }

    private sealed class FakeAccountRepository : IAccountRepository
    {
        private long _nextId = 1;

        public HashSet<string> ExistingPhones { get; } = new();
        public List<UserAccount> Added { get; } = new();
        public int SaveCount { get; private set; }
        public bool ThrowDuplicateOnSave { get; set; }

        public Task<UserAccount?> GetAsync(long userId, CancellationToken ct = default) =>
            Task.FromResult(Added.SingleOrDefault(a => a.UserId == userId));

        public Task<bool> PhoneExistsAsync(string phone, CancellationToken ct = default) =>
            Task.FromResult(ExistingPhones.Contains(phone));

        // Mirrors HiLo: the id is assigned on add.
        public Task AddAsync(UserAccount account, CancellationToken ct = default)
        {
            typeof(UserAccount).GetProperty(nameof(UserAccount.UserId))!.SetValue(account, _nextId++);
            Added.Add(account);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct = default)
        {
            if (ThrowDuplicateOnSave)
                throw new DuplicatePhoneException("duplicate");

            SaveCount++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeWalletRepository : IWalletRepository
    {
        public List<Wallet> Added { get; } = new();

        public Task<Wallet?> GetAsync(long walletId) => Task.FromResult<Wallet?>(null);

        public Task AddAsync(Wallet wallet)
        {
            Added.Add(wallet);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync() =>
            throw new InvalidOperationException("Registration must save once, through the account repository.");

        public Task<Wallet?> GetSystemWalletAsync() => Task.FromResult<Wallet?>(null);
    }
}