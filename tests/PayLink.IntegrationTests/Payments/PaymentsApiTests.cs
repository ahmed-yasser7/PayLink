using System.Net;
using System.Net.Http.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

using PayLink.API.Payments;
using PayLink.Application.Billers;
using PayLink.Application.Fraud;
using PayLink.Application.Notifications;
using PayLink.Application.Payments;
using PayLink.Application.Wallets;
using PayLink.Domain.Common;
using PayLink.Domain.Payments;
using PayLink.Domain.Wallets;

namespace PayLink.IntegrationTests.Payments;

/// <summary>
/// The payment endpoints over HTTP, with the real wiring (options, fraud chain, fee calculator, stand-in catalog,
/// PayBill). Only what needs a database or a live biller is replaced: payment store, wallet, biller adapters,
/// and the account lookups (verification level, customer phone).
/// Brief 3.4: integration tests for the API; hard case 1 through the API.
/// </summary>
public class PaymentsApiTests
{
    private const long CustomerId = 7;
    private const long WalletId = 70;
    private const long ElectricityServiceId = 1;   // stand-in catalog: electricity, ElectroCo, fee 2.50

    private sealed record Host(HttpClient Client, ApiBiller Biller, ApiWallet Wallet);

    private static Host CreateHost()
    {
        var biller = new ApiBiller();
        var wallet = new ApiWallet();
        var walletRecords = new ApiWalletRecords();
        walletRecords.Add(WalletId, CustomerId);
        var payments = new InMemoryPayments();

        var factory = new WebApplicationFactory<global::Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IPaymentRepository>(payments);
                services.AddSingleton<IWalletService>(wallet);
                services.AddSingleton<IWalletRepository>(walletRecords);
                services.AddSingleton<IBillerAdapterFactory>(new ApiBillerFactory(biller));
                services.AddSingleton<IVerificationLevelPort>(new ApiAccountLookups());
                services.AddSingleton<ICustomerContactPort>(new ApiAccountLookups());
            });
        });

        return new Host(factory.CreateClient(), biller, wallet);
    }

    private static object PayBody(long serviceId = ElectricityServiceId) => new
    {
        customerUserId = CustomerId,
        walletId = WalletId,
        serviceId,
        inputs = new Dictionary<string, string> { ["meterNumber"] = "12345678" },
        billAmount = 350.00m,
        inquiryReference = "BILL-1"
    };

    private static Task<HttpResponseMessage> PayAsync(HttpClient client, string? idempotencyKey, object? body = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/payments")
        {
            Content = JsonContent.Create(body ?? PayBody())
        };
        if (idempotencyKey is not null)
        {
            request.Headers.Add(PaymentsController.IdempotencyHeader, idempotencyKey);
        }

        return client.SendAsync(request);
    }

    // ---------- Inquiry ----------

    [Fact]
    public async Task Inquiry_KnownService_ReturnsBillFeeAndTotal()
    {
        var host = CreateHost();

        var response = await host.Client.PostAsJsonAsync("/api/payments/inquiries", new
        {
            serviceId = ElectricityServiceId,
            inputs = new Dictionary<string, string> { ["meterNumber"] = "12345678" }
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<InquiryResponseDto>();
        Assert.NotNull(body);
        Assert.Equal("Found", body.Status);
        Assert.Equal(350.00m, body.BillAmount);
        Assert.Equal(2.50m, body.Fee);
        Assert.Equal(352.50m, body.Total);
    }

    [Fact]
    public async Task Inquiry_UnknownService_Returns404()
    {
        var host = CreateHost();

        var response = await host.Client.PostAsJsonAsync("/api/payments/inquiries", new
        {
            serviceId = 424242,
            inputs = new Dictionary<string, string>()
        });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ---------- Pay ----------

    [Fact]
    public async Task Pay_NewPayment_Returns201WithLocation_AndCompletes()
    {
        var host = CreateHost();

        var response = await PayAsync(host.Client, "idem-api-1");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PayResponseDto>();
        Assert.NotNull(body);
        Assert.Equal("Completed", body.Status);
        Assert.Equal(352.50m, body.Total);
        Assert.False(body.IsReplay);
        Assert.EndsWith($"/api/payments/{body.Reference}", response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task HardCase1_SameIdempotencyKeyTwice_SecondReturns200WithTheSameResult_OneCharge()
    {
        var host = CreateHost();

        var first = await PayAsync(host.Client, "idem-api-1");
        var second = await PayAsync(host.Client, "idem-api-1");

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var firstBody = await first.Content.ReadFromJsonAsync<PayResponseDto>();
        var secondBody = await second.Content.ReadFromJsonAsync<PayResponseDto>();
        Assert.Equal(firstBody!.Reference, secondBody!.Reference);
        Assert.True(secondBody.IsReplay);
        Assert.Equal(1, host.Biller.PayCalls);
        Assert.Equal(1, host.Wallet.Holds);
    }

    [Fact]
    public async Task Pay_WithoutIdempotencyKey_Returns400_AndChargesNothing()
    {
        var host = CreateHost();

        var response = await PayAsync(host.Client, idempotencyKey: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, host.Wallet.Holds);
    }

    [Fact]
    public async Task Pay_UnknownService_Returns404_AndChargesNothing()
    {
        var host = CreateHost();

        var response = await PayAsync(host.Client, "idem-api-2", PayBody(serviceId: 424242));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, host.Wallet.Holds);
    }

    // ---------- Get by reference ----------

    [Fact]
    public async Task GetByReference_ReturnsStatusAndFullHistory()
    {
        var host = CreateHost();
        var paid = await (await PayAsync(host.Client, "idem-api-3")).Content.ReadFromJsonAsync<PayResponseDto>();

        var response = await host.Client.GetAsync($"/api/payments/{paid!.Reference}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var details = await response.Content.ReadFromJsonAsync<PaymentDetailsDto>();
        Assert.NotNull(details);
        Assert.Equal("Completed", details.Status);
        Assert.Equal(
            new[] { "Initiated", "FundsHeld", "SentToBiller", "Completed" },
            details.History.Select(h => h.To));
        Assert.Null(details.History[0].From);
    }

    [Fact]
    public async Task GetByReference_Unknown_Returns404()
    {
        var host = CreateHost();

        var response = await host.Client.GetAsync("/api/payments/PL-DOES-NOT-EXIST");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ---------- Stand-ins for the database and the live billers ----------

    private sealed class InMemoryPayments : IPaymentRepository
    {
        private readonly object _gate = new();
        private readonly List<Payment> _saved = new();
        private readonly List<Payment> _pending = new();

        public Task<Payment?> GetByReferenceAsync(string reference, CancellationToken ct = default)
        {
            lock (_gate)
            {
                return Task.FromResult(_saved.SingleOrDefault(p => p.Reference == reference));
            }
        }

        public Task<Payment?> GetByIdempotencyKeyAsync(long customerUserId, string idempotencyKey, CancellationToken ct = default)
        {
            lock (_gate)
            {
                return Task.FromResult(_saved.SingleOrDefault(
                    p => p.CustomerUserId == customerUserId && p.IdempotencyKey == idempotencyKey));
            }
        }

        public Task AddAsync(Payment payment, CancellationToken ct = default)
        {
            lock (_gate)
            {
                _pending.Add(payment);
            }

            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct = default)
        {
            lock (_gate)
            {
                _saved.AddRange(_pending);
                _pending.Clear();
            }

            return Task.CompletedTask;
        }
    }

    private sealed class ApiWallet : IWalletService
    {
        private int _holds;

        public int Holds => _holds;

        private static WalletOperationResult Ok() => new(WalletOperationStatus.Succeeded, Array.Empty<long>());

        public Task<WalletBalance?> GetBalanceAsync(long walletId, CancellationToken ct = default) =>
            Task.FromResult<WalletBalance?>(null);

        public Task<WalletOperationResult> HoldFundsAsync(HoldRequest request, CancellationToken ct = default)
        {
            Interlocked.Increment(ref _holds);
            return Task.FromResult(Ok());
        }

        public Task<WalletOperationResult> SettleHoldAsync(SettleRequest request, CancellationToken ct = default) =>
            Task.FromResult(Ok());

        public Task<WalletOperationResult> ReleaseHoldAsync(ReleaseRequest request, CancellationToken ct = default) =>
            Task.FromResult(Ok());

        public Task<WalletOperationResult> CreditAsync(CreditRequest request, CancellationToken ct = default) =>
            Task.FromResult(Ok());
    }

    private sealed class ApiWalletRecords : IWalletRepository
    {
        private readonly Dictionary<long, Wallet> _wallets = new();

        public void Add(long walletId, long ownerUserId) =>
            _wallets[walletId] = new Wallet { WalletId = walletId, OwnerAccountId = ownerUserId, OwnerType = WalletOwnerType.Customer };

        public Task<Wallet?> GetAsync(long walletId) =>
            Task.FromResult(_wallets.TryGetValue(walletId, out var wallet) ? wallet : null);

        public Task AddAsync(Wallet wallet) => throw new NotSupportedException();

        public Task SaveChangesAsync() => throw new NotSupportedException();

        public Task<Wallet?> GetSystemWalletAsync() => Task.FromResult<Wallet?>(null);
    }

    /// <summary>Answers every biller: bill of 350 EGP found, payment confirmed.</summary>
    private sealed class ApiBiller : IBillerAdapter
    {
        private int _payCalls;

        public int PayCalls => _payCalls;

        public Task<InquiryResult> InquireAsync(InquiryRequest request, CancellationToken ct = default) =>
            Task.FromResult(new InquiryResult(InquiryStatus.Found, Money.Egp(350m), "BILL-1"));

        public Task<BillerPaymentResult> PayAsync(BillerPaymentRequest request, CancellationToken ct = default)
        {
            Interlocked.Increment(ref _payCalls);
            return Task.FromResult(new BillerPaymentResult(BillerPaymentStatus.Paid, "TX-1", null, null));
        }

        public Task<BillerStatusResult> QueryStatusAsync(string paymentReference, CancellationToken ct = default) =>
            Task.FromResult(new BillerStatusResult(BillerStatusKind.Paid, null, null));
    }

    private sealed class ApiBillerFactory(IBillerAdapter adapter) : IBillerAdapterFactory
    {
        public IBillerAdapter? GetAdapter(string billerCode) => adapter;
    }

    // The customer is Basic and has a phone, as a registered customer would.
    private sealed class ApiAccountLookups : IVerificationLevelPort, ICustomerContactPort
    {
        public Task<VerificationLevel> GetVerificationLevelAsync(long customerUserId, CancellationToken ct = default) =>
            Task.FromResult(VerificationLevel.Basic);

        public Task<string?> GetPhoneAsync(long customerUserId, CancellationToken ct = default) =>
            Task.FromResult<string?>("+201012345678");
    }
}