using System.Collections.Concurrent;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using PayLink.Application.Payments;
using PayLink.Domain.Common;
using PayLink.Domain.Payments;
using PayLink.Infrastructure;

namespace PayLink.UnitTests.Payments;

public class PaymentResolverTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T1 = T0.AddMinutes(2);

    private static (IPaymentResolver Resolver, FakePaymentRepository Repo, CapturingLoggerProvider Logs) CreateSut(
        FakePaymentRepository? repo = null)
    {
        repo ??= new FakePaymentRepository();
        var logs = new CapturingLoggerProvider();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Server=localhost,1433;Database=PayLinkUnitTest;TrustServerCertificate=True"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging(b =>
        {
            b.ClearProviders();
            b.AddProvider(logs);
            b.SetMinimumLevel(LogLevel.Trace);
        });
        services.AddPersistence(config);
        services.AddScoped<IPaymentRepository>(_ => repo);
        services.AddSingleton<TimeProvider>(new FixedTimeProvider(T1));

        var provider = services.BuildServiceProvider();
        var scope = provider.CreateScope();
        return (scope.ServiceProvider.GetRequiredService<IPaymentResolver>(), repo, logs);
    }

    private static Payment CreatePaymentInState(string reference, PaymentStatus status)
    {
        var payment = Payment.Create(reference, 1L, "TOPUPNET", $"idem-{reference}", Money.Egp(100m), Money.Egp(1.50m), T0);
        switch (status)
        {
            case PaymentStatus.Initiated:
                break;
            case PaymentStatus.FundsHeld:
                payment.ApproveAndHoldFunds(T0);
                break;
            case PaymentStatus.SentToBiller:
                payment.ApproveAndHoldFunds(T0);
                payment.SendToBiller(T0);
                break;
            case PaymentStatus.Unknown:
                payment.ApproveAndHoldFunds(T0);
                payment.SendToBiller(T0);
                payment.MarkUnknown(T0);
                break;
            case PaymentStatus.Completed:
                payment.ApproveAndHoldFunds(T0);
                payment.SendToBiller(T0);
                payment.ApplyBillerSuccess(T0);
                break;
            case PaymentStatus.Failed:
                payment.ApproveAndHoldFunds(T0);
                payment.SendToBiller(T0);
                payment.ApplyBillerRefusal("Prior refusal", T0);
                break;
            case PaymentStatus.Rejected:
                payment.Reject("Rejected", T0);
                break;
            case PaymentStatus.Refunded:
                payment.ApproveAndHoldFunds(T0);
                payment.SendToBiller(T0);
                payment.ApplyBillerRefusal("Prior refusal", T0);
                payment.MarkRefunded(T0);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(status));
        }
        return payment;
    }

    [Theory]
    [InlineData(PaymentStatus.SentToBiller)]
    [InlineData(PaymentStatus.Unknown)]
    public async Task ResolveAsync_BillerPaid_AppliesTransitionAndSaves(PaymentStatus initial)
    {
        var (resolver, repo, logs) = CreateSut();
        var payment = CreatePaymentInState("PL-RES-1", initial);
        repo.Seed(payment);

        var result = await resolver.ResolveAsync(new ResolvePaymentCommand(
            "PL-RES-1",
            ResolutionOutcome.BillerPaid,
            ResolutionSource.Callback,
            "EXT-1",
            null));

        Assert.Equal(ResolveStatus.Applied, result.Status);
        Assert.Equal(PaymentStatus.Completed, repo.LastSaved!.Status);
        Assert.Equal(T1, repo.LastSaved!.History[^1].OccurredAt);
        Assert.Equal(1, repo.SaveCount);
        Assert.Contains(logs.Entries, e => e.HasStructuredReference("PL-RES-1"));
    }

    [Fact]
    public async Task ResolveAsync_BillerFailed_RecordsReasonAndSaves()
    {
        var (resolver, repo, logs) = CreateSut();
        var payment = CreatePaymentInState("PL-RES-2", PaymentStatus.Unknown);
        repo.Seed(payment);

        var result = await resolver.ResolveAsync(new ResolvePaymentCommand(
            "PL-RES-2",
            ResolutionOutcome.BillerFailed,
            ResolutionSource.Reconciliation,
            null,
            "Settlement missing"));

        Assert.Equal(ResolveStatus.Applied, result.Status);
        Assert.Equal(PaymentStatus.Failed, repo.LastSaved!.Status);
        Assert.Equal("Settlement missing", repo.LastSaved!.History[^1].Reason);
        Assert.Equal(1, repo.SaveCount);
        Assert.Contains(logs.Entries, e => e.HasStructuredReference("PL-RES-2"));
    }

    [Fact]
    public async Task ResolveAsync_UnknownReference_ReturnsPaymentNotFoundAndLogsWarning()
    {
        var (resolver, repo, logs) = CreateSut();

        var result = await resolver.ResolveAsync(new ResolvePaymentCommand(
            "PL-MISSING",
            ResolutionOutcome.BillerPaid,
            ResolutionSource.Callback,
            "EXT-404",
            null));

        Assert.Equal(ResolveStatus.PaymentNotFound, result.Status);
        Assert.Equal(0, repo.SaveCount);
        Assert.Contains(logs.Entries, e => e.Level == LogLevel.Warning && e.HasStructuredReference("PL-MISSING"));
    }

    [Theory]
    [InlineData(PaymentStatus.Completed)]
    [InlineData(PaymentStatus.Rejected)]
    [InlineData(PaymentStatus.Refunded)]
    public async Task ResolveAsync_AlreadyFinal_ReturnsAlreadyFinalWithoutSaving(PaymentStatus finalStatus)
    {
        var (resolver, repo, logs) = CreateSut();
        var payment = CreatePaymentInState("PL-FINAL", finalStatus);
        repo.Seed(payment);

        var result = await resolver.ResolveAsync(new ResolvePaymentCommand(
            "PL-FINAL",
            ResolutionOutcome.BillerPaid,
            ResolutionSource.Callback,
            "EXT-FIN",
            null));

        Assert.Equal(ResolveStatus.AlreadyFinal, result.Status);
        Assert.Equal(0, repo.SaveCount);
        Assert.Contains(logs.Entries, e => e.Level == LogLevel.Information && e.HasStructuredReference("PL-FINAL"));
    }

    [Theory]
    [InlineData(PaymentStatus.Initiated)]
    [InlineData(PaymentStatus.FundsHeld)]
    [InlineData(PaymentStatus.Failed)]
    public async Task ResolveAsync_InvalidTransition_ReturnsInvalidTransitionWithoutSaving(PaymentStatus initial)
    {
        var (resolver, repo, logs) = CreateSut();
        var payment = CreatePaymentInState("PL-INV", initial);
        repo.Seed(payment);

        var result = await resolver.ResolveAsync(new ResolvePaymentCommand(
            "PL-INV",
            ResolutionOutcome.BillerPaid,
            ResolutionSource.StatusRetry,
            null,
            null));

        Assert.Equal(ResolveStatus.InvalidTransition, result.Status);
        Assert.Equal(0, repo.SaveCount);
        Assert.Contains(logs.Entries, e => e.Level == LogLevel.Warning && e.HasStructuredReference("PL-INV"));
    }

    [Fact]
    public async Task ResolveAsync_OnConcurrencyConflictOnce_ReloadsAndReturnsAlreadyFinal()
    {
        var repo = new FakePaymentRepository();
        var stale = CreatePaymentInState("PL-CONC", PaymentStatus.SentToBiller);
        var winner = CreatePaymentInState("PL-CONC", PaymentStatus.Completed);

        repo.QueueLoad(stale);
        repo.QueueSaveException(new PaymentConcurrencyException("Conflict"));
        repo.QueueLoad(winner);

        var (resolver, _, logs) = CreateSut(repo);

        var result = await resolver.ResolveAsync(new ResolvePaymentCommand(
            "PL-CONC",
            ResolutionOutcome.BillerPaid,
            ResolutionSource.Callback,
            "EXT-C1",
            null));

        Assert.Equal(ResolveStatus.AlreadyFinal, result.Status);
        Assert.Contains(logs.Entries, e => e.HasStructuredReference("PL-CONC"));
    }

    [Fact]
    public async Task ResolveAsync_OnRepeatedConcurrencyConflict_DoesNotSwallowException()
    {
        var repo = new FakePaymentRepository();
        repo.QueueLoad(CreatePaymentInState("PL-CONC-FAIL", PaymentStatus.SentToBiller));
        repo.QueueSaveException(new PaymentConcurrencyException("Conflict 1"));
        repo.QueueLoad(CreatePaymentInState("PL-CONC-FAIL", PaymentStatus.SentToBiller));
        repo.QueueSaveException(new PaymentConcurrencyException("Conflict 2"));

        var (resolver, _, _) = CreateSut(repo);

        await Assert.ThrowsAsync<PaymentConcurrencyException>(() => resolver.ResolveAsync(new ResolvePaymentCommand(
            "PL-CONC-FAIL",
            ResolutionOutcome.BillerPaid,
            ResolutionSource.Callback,
            "EXT-C2",
            null)));
    }

    [Fact]
    public async Task ResolveAsync_TwoParallelResolves_YieldExactlyOneAppliedAndOneAlreadyFinal()
    {
        var repo = new FakePaymentRepository();
        var barrier = new Barrier(2);
        repo.Seed(CreatePaymentInState("PL-PAR", PaymentStatus.SentToBiller));
        repo.OnBeforeSave = () => barrier.SignalAndWait(TimeSpan.FromSeconds(5));

        var (resolver1, _, _) = CreateSut(repo);
        var (resolver2, _, _) = CreateSut(repo);

        var cmd = new ResolvePaymentCommand("PL-PAR", ResolutionOutcome.BillerPaid, ResolutionSource.Callback, "EXT-P", null);
        var results = await Task.WhenAll(
            Task.Run(() => resolver1.ResolveAsync(cmd)),
            Task.Run(() => resolver2.ResolveAsync(cmd)));

        Assert.Single(results, r => r.Status == ResolveStatus.Applied);
        Assert.Single(results, r => r.Status == ResolveStatus.AlreadyFinal);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakePaymentRepository : IPaymentRepository
    {
        private readonly object _gate = new();
        private readonly AsyncLocal<Payment?> _lastLoaded = new();
        private readonly Dictionary<string, (Payment Payment, int Version)> _store = new(StringComparer.Ordinal);
        private readonly Queue<Payment> _queuedLoads = new();
        private readonly Queue<Exception> _queuedSaveExceptions = new();
        private readonly Dictionary<Payment, int> _loadedVersions = new(ReferenceEqualityComparer.Instance);

        public int SaveCount { get; private set; }
        public Payment? LastSaved { get; private set; }
        public Action? OnBeforeSave { get; set; }

        public void Seed(Payment payment)
        {
            lock (_gate)
            {
                _store[payment.Reference] = (CloneAtStatus(payment), 1);
            }
        }

        public void QueueLoad(Payment payment)
        {
            lock (_gate)
            {
                _queuedLoads.Enqueue(payment);
            }
        }

        public void QueueSaveException(Exception ex)
        {
            lock (_gate)
            {
                _queuedSaveExceptions.Enqueue(ex);
            }
        }

        public Task<Payment?> GetByReferenceAsync(string reference, CancellationToken ct = default)
        {
            lock (_gate)
            {
                if (_queuedLoads.Count > 0)
                {
                    return Task.FromResult<Payment?>(_queuedLoads.Dequeue());
                }

                if (!_store.TryGetValue(reference, out var entry))
                {
                    return Task.FromResult<Payment?>(null);
                }

                var copy = CloneAtStatus(entry.Payment);
                _loadedVersions[copy] = entry.Version;
                _lastLoaded.Value = copy;
                return Task.FromResult<Payment?>(copy);
            }
        }

        public Task<Payment?> GetByIdempotencyKeyAsync(long customerUserId, string idempotencyKey, CancellationToken ct = default) =>
            Task.FromResult<Payment?>(null);

        public Task AddAsync(Payment payment, CancellationToken ct = default)
        {
            lock (_gate)
            {
                _store[payment.Reference] = (payment, 1);
            }
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct = default)
        {
            OnBeforeSave?.Invoke();

            lock (_gate)
            {
                if (_queuedSaveExceptions.Count > 0)
                {
                    throw _queuedSaveExceptions.Dequeue();
                }

                // Save only the copy this caller loaded, as a real DbContext would.
                var tracked = _lastLoaded.Value;
                if (tracked is not null
                    && _loadedVersions.TryGetValue(tracked, out var loadedVersion)
                    && _store.TryGetValue(tracked.Reference, out var current))
                {
                    if (loadedVersion != current.Version)
                    {
                        _loadedVersions.Remove(tracked);
                        throw new PaymentConcurrencyException("Simulated concurrency conflict.");
                    }

                    _store[tracked.Reference] = (CloneAtStatus(tracked), current.Version + 1);
                    _loadedVersions[tracked] = current.Version + 1;
                    SaveCount++;
                    LastSaved = tracked;
                }
            }

            return Task.CompletedTask;
        }

        private static Payment CloneAtStatus(Payment source) => CreatePaymentInState(source.Reference, source.Status);
    }

    private sealed record LogEntry(LogLevel Level, IReadOnlyList<KeyValuePair<string, object?>> State)
    {
        public bool HasStructuredReference(string reference) =>
            State.Any(kv => kv.Key == "PaymentReference" && string.Equals(kv.Value?.ToString(), reference, StringComparison.Ordinal));
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<LogEntry> Entries { get; } = new();
        public ILogger CreateLogger(string categoryName) => new CapturingLogger(Entries);
        public void Dispose() { }

        private sealed class CapturingLogger(ConcurrentQueue<LogEntry> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                var pairs = state as IEnumerable<KeyValuePair<string, object?>> ?? Array.Empty<KeyValuePair<string, object?>>();
                entries.Enqueue(new LogEntry(logLevel, pairs.ToArray()));
            }
        }
    }
}