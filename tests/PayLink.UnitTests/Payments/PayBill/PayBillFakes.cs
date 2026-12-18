using PayLink.Application.Billers;
using PayLink.Application.Fees;
using PayLink.Application.Fraud;
using PayLink.Application.Payments;
using PayLink.Application.Wallets;
using PayLink.Domain.Common;
using PayLink.Domain.Payments;
using PayLink.Domain.Wallets;

namespace PayLink.UnitTests.Payments.PayBill;

/// <summary>
/// Builds a PayBillService wired to in-memory fakes. Each fake records its calls,
/// so tests can check "one hold", "one biller call", "nothing released".
/// </summary>
internal sealed class PayBillTestBed
{
    public static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    public const long CustomerId = 7;
    public const long WalletId = 70;
    public const long ElectricityServiceId = 1;
    public const string ElectroCo = "electroco";

    public FakePaymentRepository Payments { get; } = new();
    public FakeServiceLookup Services { get; } = new();
    public FakeFeeCalculator Fees { get; } = new();
    public FakeFraudRule Fraud { get; } = new();
    public FakeWalletService Wallets { get; } = new();
    public FakeWalletRepository WalletRecords { get; } = new();
    public FakeBillerAdapter Biller { get; } = new();
    public SequentialReferenceGenerator References { get; } = new();

    public PayBillTestBed()
    {
        Services.Add(ElectricityServiceId, ElectroCo);
        WalletRecords.Add(WalletId, CustomerId);
    }

    public PayBillService CreateService() =>
        new(
            Payments,
            Services,
            Fees,
            Fraud,
            Wallets,
            WalletRecords,
            new FakeBillerAdapterFactory(ElectroCo, Biller),
            References,
            new FixedTimeProvider(Now));

    /// <summary>The 350 EGP electricity bill from brief section 2.2.</summary>
    public static PayBillCommand ElectricityBill(string idempotencyKey = "idem-1") =>
        new(
            CustomerId,
            WalletId,
            ElectricityServiceId,
            new Dictionary<string, string> { ["meterNumber"] = "12345678" },
            Money.Egp(350m),
            idempotencyKey);
}

internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

internal sealed class SequentialReferenceGenerator : IPaymentReferenceGenerator
{
    private int _next;

    public string NewReference() => $"PL-{Interlocked.Increment(ref _next):D4}";
}

internal sealed class FakeServiceLookup : IServiceLookupPort
{
    private readonly Dictionary<long, string> _billerCodes = new();

    public void Add(long serviceId, string billerCode) => _billerCodes[serviceId] = billerCode;

    public Task<string?> GetBillerCodeAsync(long serviceId, CancellationToken ct = default) =>
        Task.FromResult(_billerCodes.TryGetValue(serviceId, out var code) ? code : null);
}

/// <summary>Fixed 2.50 EGP fee (electricity) and 40% agent commission.</summary>
internal sealed class FakeFeeCalculator : IFeeCalculator
{
    public Money Fee { get; set; } = Money.Egp(2.50m);

    public Task<Money> CalculateFeeAsync(long serviceId, Money billAmount, DateTimeOffset at, CancellationToken ct = default) =>
        Task.FromResult(Fee);

    public Money CalculateAgentCommission(Money fee) => fee.Percent(0.40m);
}

/// <summary>Stands in for the whole fraud chain. Passes unless told to reject.</summary>
internal sealed class FakeFraudRule : IFraudRule
{
    public FraudCheckResult Result { get; set; } = FraudCheckResult.Pass();
    public List<FraudContext> Checked { get; } = new();

    public IFraudRule SetNext(IFraudRule next) => next;

    public Task<FraudCheckResult> CheckAsync(FraudContext context, CancellationToken ct = default)
    {
        Checked.Add(context);
        return Task.FromResult(Result);
    }
}

internal sealed class FakeWalletService : IWalletService
{
    public WalletOperationStatus HoldStatus { get; set; } = WalletOperationStatus.Succeeded;
    public List<HoldRequest> Holds { get; } = new();
    public List<SettleRequest> Settles { get; } = new();
    public List<ReleaseRequest> Releases { get; } = new();

    public Task<WalletBalance?> GetBalanceAsync(long walletId, CancellationToken ct = default) =>
        Task.FromResult<WalletBalance?>(null);

    public Task<WalletOperationResult> HoldFundsAsync(HoldRequest request, CancellationToken ct = default)
    {
        Holds.Add(request);
        return Task.FromResult(new WalletOperationResult(HoldStatus, Array.Empty<long>()));
    }

    public Task<WalletOperationResult> SettleHoldAsync(SettleRequest request, CancellationToken ct = default)
    {
        Settles.Add(request);
        return Task.FromResult(new WalletOperationResult(WalletOperationStatus.Succeeded, Array.Empty<long>()));
    }

    public Task<WalletOperationResult> ReleaseHoldAsync(ReleaseRequest request, CancellationToken ct = default)
    {
        Releases.Add(request);
        return Task.FromResult(new WalletOperationResult(WalletOperationStatus.Succeeded, Array.Empty<long>()));
    }

    public Task<WalletOperationResult> CreditAsync(CreditRequest request, CancellationToken ct = default) =>
        Task.FromResult(new WalletOperationResult(WalletOperationStatus.Succeeded, Array.Empty<long>()));
}

/// <summary>Wallet records by id with their owner. PayBill only reads them (ownership check).</summary>
internal sealed class FakeWalletRepository : IWalletRepository
{
    private readonly Dictionary<long, Wallet> _wallets = new();

    public void Add(long walletId, long ownerUserId, WalletOwnerType ownerType = WalletOwnerType.Customer) =>
        _wallets[walletId] = new Wallet { WalletId = walletId, OwnerAccountId = ownerUserId, OwnerType = ownerType };

    public Task<Wallet?> GetAsync(long walletId) =>
        Task.FromResult(_wallets.TryGetValue(walletId, out var wallet) ? wallet : null);

    public Task AddAsync(Wallet wallet) => throw new NotSupportedException("PayBill never creates wallets.");

    public Task SaveChangesAsync() => throw new NotSupportedException("PayBill never saves wallets.");

    public Task<Wallet?> GetSystemWalletAsync() => Task.FromResult<Wallet?>(null);
}

internal sealed class FakeBillerAdapter : IBillerAdapter
{
    public BillerPaymentResult PayResult { get; set; } =
        new(BillerPaymentStatus.Paid, "EC-TX-1", null, null);

    public List<BillerPaymentRequest> PayRequests { get; } = new();

    public Task<InquiryResult> InquireAsync(InquiryRequest request, CancellationToken ct = default) =>
        Task.FromResult(new InquiryResult(InquiryStatus.Found, Money.Egp(350m), "BILL-1"));

    public Task<BillerPaymentResult> PayAsync(BillerPaymentRequest request, CancellationToken ct = default)
    {
        PayRequests.Add(request);
        return Task.FromResult(PayResult);
    }

    public Task<BillerStatusResult> QueryStatusAsync(string paymentReference, CancellationToken ct = default) =>
        Task.FromResult(new BillerStatusResult(BillerStatusKind.StillPending, null, null));
}

internal sealed class FakeBillerAdapterFactory(string billerCode, IBillerAdapter adapter) : IBillerAdapterFactory
{
    public IBillerAdapter? GetAdapter(string code) =>
        string.Equals(code, billerCode, StringComparison.OrdinalIgnoreCase) ? adapter : null;
}

/// <summary>
/// In-memory payment store. Keeps the same Payment objects (like a tracked EF entity).
/// SimulateConcurrentDuplicate mimics two identical requests at the same moment: the lookup
/// misses, then the database unique index rejects the second insert.
/// </summary>
internal sealed class FakePaymentRepository : IPaymentRepository
{
    private readonly List<Payment> _saved = new();
    private readonly List<Payment> _pending = new();
    private Payment? _concurrentWinner;

    public IReadOnlyList<Payment> Saved => _saved;
    public int SaveCount { get; private set; }

    public void Seed(Payment payment) => _saved.Add(payment);

    /// <summary>The next idempotency lookup misses; the next save of a new payment throws DuplicatePaymentException
    /// because <paramref name="winner"/> was saved by another request in between.</summary>
    public void SimulateConcurrentDuplicate(Payment winner) => _concurrentWinner = winner;

    public Task<Payment?> GetByReferenceAsync(string reference, CancellationToken ct = default) =>
        Task.FromResult(_saved.SingleOrDefault(p => p.Reference == reference));

    public Task<Payment?> GetByIdempotencyKeyAsync(long customerUserId, string idempotencyKey, CancellationToken ct = default)
    {
        if (_concurrentWinner is not null && !_saved.Contains(_concurrentWinner))
        {
            return Task.FromResult<Payment?>(null);
        }

        return Task.FromResult(_saved.SingleOrDefault(
            p => p.CustomerUserId == customerUserId && p.IdempotencyKey == idempotencyKey));
    }

    public Task AddAsync(Payment payment, CancellationToken ct = default)
    {
        _pending.Add(payment);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken ct = default)
    {
        if (_concurrentWinner is not null && _pending.Count > 0)
        {
            _saved.Add(_concurrentWinner);
            _concurrentWinner = null;
            _pending.Clear();
            throw new DuplicatePaymentException("A payment with this idempotency key already exists.");
        }

        _saved.AddRange(_pending);
        _pending.Clear();
        SaveCount++;
        return Task.CompletedTask;
    }
}