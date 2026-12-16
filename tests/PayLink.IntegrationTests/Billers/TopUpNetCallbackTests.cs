using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using PayLink.Application.Payments;
using PayLink.Domain.Common;
using PayLink.Domain.Payments;

using Xunit;

namespace PayLink.IntegrationTests.Billers;

public class TopUpNetCallbackTests
{
    private const string Endpoint = "/api/callbacks/topupnet";
    private static readonly DateTimeOffset T0 = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private static (WebApplicationFactory<global::Program> Factory, HttpClient Client, FakePaymentResolver Resolver, CapturingLoggerProvider Logs) CreateHost()
    {
        var resolver = new FakePaymentResolver();
        var logs = new CapturingLoggerProvider();

        var factory = new WebApplicationFactory<global::Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureLogging(logging =>
            {
                logging.ClearProviders();
                logging.AddProvider(logs);
                logging.SetMinimumLevel(LogLevel.Trace);
            });
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IPaymentResolver>(resolver);
            });
        });

        var client = factory.CreateClient();
        return (factory, client, resolver, logs);
    }

    private static Payment CreatePayment(string reference, PaymentStatus targetStatus)
    {
        var p = Payment.Create(reference, 1L, "TOPUPNET", $"idem-{reference}", Money.Egp(50m), Money.Egp(1m), T0);
        switch (targetStatus)
        {
            case PaymentStatus.Initiated:
                break;
            case PaymentStatus.FundsHeld:
                p.ApproveAndHoldFunds(T0);
                break;
            case PaymentStatus.SentToBiller:
                p.ApproveAndHoldFunds(T0);
                p.SendToBiller(T0);
                break;
            case PaymentStatus.Completed:
                p.ApproveAndHoldFunds(T0);
                p.SendToBiller(T0);
                p.ApplyBillerSuccess(T0);
                break;
            case PaymentStatus.Failed:
                p.ApproveAndHoldFunds(T0);
                p.SendToBiller(T0);
                p.ApplyBillerRefusal("Prior failure", T0);
                break;
            case PaymentStatus.Refunded:
                p.ApproveAndHoldFunds(T0);
                p.SendToBiller(T0);
                p.ApplyBillerRefusal("Prior failure", T0);
                p.MarkRefunded(T0);
                break;
            case PaymentStatus.Rejected:
                p.Reject("Rejected", T0);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(targetStatus));
        }

        return p;
    }

    [Fact]
    public async Task Callback_Success_CompletesPayment_AndReturns200()
    {
        var (factory, client, resolver, _) = CreateHost();
        using var _ = factory;
        var payment = CreatePayment("PL-CB-001", PaymentStatus.SentToBiller);
        resolver.Seed(payment);

        var response = await client.PostAsJsonAsync(Endpoint, new
        {
            reference = "PL-CB-001",
            status = "success",
            transactionId = "TN-123456789",
            reason = (string?)null
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(PaymentStatus.Completed, payment.Status);
        Assert.Single(resolver.Commands);
        Assert.Equal(ResolutionOutcome.BillerPaid, resolver.Commands[0].Outcome);
        Assert.Equal(ResolutionSource.Callback, resolver.Commands[0].Source);
        Assert.Equal("TN-123456789", resolver.Commands[0].ExternalEventId);
    }

    [Fact] // Hard case 6
    public async Task Callback_DuplicateSuccess_CompletesOnce_LogsDuplicateWithReference_AndReturns200()
    {
        var (factory, client, resolver, logs) = CreateHost();
        using var _ = factory;
        var payment = CreatePayment("PL-CB-DUP", PaymentStatus.SentToBiller);
        resolver.Seed(payment);

        var payload = new
        {
            reference = "PL-CB-DUP",
            status = "success",
            transactionId = "TN-DUP-001",
            reason = (string?)null
        };

        var first = await client.PostAsJsonAsync(Endpoint, payload);
        var second = await client.PostAsJsonAsync(Endpoint, payload);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(PaymentStatus.Completed, payment.Status);
        Assert.Equal(1, payment.History.Count(h => h.To == PaymentStatus.Completed));

        var duplicateLog = logs.Entries.FirstOrDefault(e =>
            e.Level == LogLevel.Information &&
            e.HasStructuredValue("PaymentReference", "PL-CB-DUP") &&
            e.Message.Contains("PL-CB-DUP", StringComparison.Ordinal));
        Assert.NotNull(duplicateLog);
    }

    [Fact]
    public async Task Callback_Failed_MarksPaymentFailed_AndFallsBackExternalEventIdToReference()
    {
        var (factory, client, resolver, _) = CreateHost();
        using var _ = factory;
        var payment = CreatePayment("PL-CB-FAIL", PaymentStatus.SentToBiller);
        resolver.Seed(payment);

        var response = await client.PostAsJsonAsync(Endpoint, new
        {
            reference = "PL-CB-FAIL",
            status = "failed",
            transactionId = (string?)null,
            reason = "TN-REJECTED"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(PaymentStatus.Failed, payment.Status);
        Assert.Equal("TN-REJECTED", payment.History[^1].Reason);
        Assert.Single(resolver.Commands);
        Assert.Equal(ResolutionOutcome.BillerFailed, resolver.Commands[0].Outcome);
        Assert.Equal("PL-CB-FAIL", resolver.Commands[0].ExternalEventId);
    }

    [Fact]
    public async Task Callback_UnknownReference_Returns404SafeError_AndLogsWarning()
    {
        var (factory, client, _, logs) = CreateHost();
        using var _ = factory;

        var response = await client.PostAsJsonAsync(Endpoint, new
        {
            reference = "PL-UNKNOWN-999",
            status = "success",
            transactionId = "TN-999",
            reason = (string?)null
        });

        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("not found", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Exception", body, StringComparison.OrdinalIgnoreCase);

        var warningLog = logs.Entries.FirstOrDefault(e =>
            e.Level == LogLevel.Warning &&
            e.HasStructuredValue("PaymentReference", "PL-UNKNOWN-999") &&
            e.Message.Contains("PL-UNKNOWN-999", StringComparison.Ordinal));
        Assert.NotNull(warningLog);
    }

    [Fact]
    public async Task Callback_AlreadyFinalPayment_IsIgnored_LogsInformation_AndReturns200()
    {
        var (factory, client, resolver, logs) = CreateHost();
        using var _ = factory;
        var payment = CreatePayment("PL-CB-FINAL", PaymentStatus.Refunded);
        resolver.Seed(payment);
        var initialHistoryCount = payment.History.Count;

        var response = await client.PostAsJsonAsync(Endpoint, new
        {
            reference = "PL-CB-FINAL",
            status = "success",
            transactionId = "TN-FINAL-1",
            reason = (string?)null
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(PaymentStatus.Refunded, payment.Status);
        Assert.Equal(initialHistoryCount, payment.History.Count);

        var infoLog = logs.Entries.FirstOrDefault(e =>
            e.Level == LogLevel.Information &&
            e.HasStructuredValue("PaymentReference", "PL-CB-FINAL") &&
            e.Message.Contains("PL-CB-FINAL", StringComparison.Ordinal));
        Assert.NotNull(infoLog);
    }

    [Fact]
    public async Task Callback_InvalidTransition_IsIgnored_LogsWarning_AndReturns200()
    {
        var (factory, client, resolver, logs) = CreateHost();
        using var _ = factory;
        var payment = CreatePayment("PL-CB-INVALID", PaymentStatus.Failed);
        resolver.Seed(payment);
        var initialHistoryCount = payment.History.Count;

        var response = await client.PostAsJsonAsync(Endpoint, new
        {
            reference = "PL-CB-INVALID",
            status = "success",
            transactionId = "TN-INV-1",
            reason = (string?)null
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(PaymentStatus.Failed, payment.Status);
        Assert.Equal(initialHistoryCount, payment.History.Count);

        var warningLog = logs.Entries.FirstOrDefault(e =>
            e.Level == LogLevel.Warning &&
            e.HasStructuredValue("PaymentReference", "PL-CB-INVALID") &&
            e.Message.Contains("PL-CB-INVALID", StringComparison.Ordinal));
        Assert.NotNull(warningLog);
    }

    [Theory]
    [InlineData("""{"reference":"","status":"success"}""")]
    [InlineData("""{"reference":"PL-1","status":"pending"}""")]
    [InlineData("""{"reference":"PL-1","status":""}""")]
    [InlineData("""{not-json""")]
    public async Task Callback_InvalidBodyOrUnknownStatus_Returns400(string json)
    {
        var (factory, client, resolver, _) = CreateHost();
        using var _ = factory;

        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        var response = await client.PostAsync(Endpoint, content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(resolver.Commands);
    }

    private sealed class FakePaymentResolver : IPaymentResolver
    {
        private readonly ConcurrentDictionary<string, Payment> _payments = new(StringComparer.Ordinal);
        public List<ResolvePaymentCommand> Commands { get; } = new();

        public void Seed(Payment payment) => _payments[payment.Reference] = payment;

        public Task<ResolveResult> ResolveAsync(ResolvePaymentCommand command, CancellationToken ct = default)
        {
            Commands.Add(command);

            if (!_payments.TryGetValue(command.PaymentReference, out var payment))
            {
                return Task.FromResult(new ResolveResult(ResolveStatus.PaymentNotFound));
            }

            var transition = command.Outcome switch
            {
                ResolutionOutcome.BillerPaid => payment.ApplyBillerSuccess(DateTimeOffset.UtcNow),
                ResolutionOutcome.BillerFailed => payment.ApplyBillerRefusal(command.Reason ?? "Biller refused", DateTimeOffset.UtcNow),
                _ => throw new ArgumentOutOfRangeException(nameof(command))
            };

            var status = transition.Status switch
            {
                TransitionStatus.Applied => ResolveStatus.Applied,
                TransitionStatus.AlreadyFinal => ResolveStatus.AlreadyFinal,
                TransitionStatus.InvalidTransition => ResolveStatus.InvalidTransition,
                _ => throw new ArgumentOutOfRangeException()
            };

            return Task.FromResult(new ResolveResult(status));
        }
    }

    private sealed record LogEntry(
        LogLevel Level,
        string Category,
        string Message,
        IReadOnlyList<KeyValuePair<string, object?>> State)
    {
        public bool HasStructuredValue(string key, string expected) =>
            State.Any(kv => kv.Key == key && string.Equals(kv.Value?.ToString(), expected, StringComparison.Ordinal));
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<LogEntry> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, Entries);

        public void Dispose() { }

        private sealed class CapturingLogger(string category, ConcurrentQueue<LogEntry> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                var structured = state as IEnumerable<KeyValuePair<string, object?>>
                    ?? Array.Empty<KeyValuePair<string, object?>>();
                entries.Enqueue(new LogEntry(logLevel, category, formatter(state, exception), structured.ToArray()));
            }
        }
    }
}