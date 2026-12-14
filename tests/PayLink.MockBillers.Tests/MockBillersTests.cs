using System.Net;
using System.Net.Http.Json;
using System.Text;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

using Xunit;

namespace PayLink.MockBillers.Tests;

public sealed class MockBillersFactory : WebApplicationFactory<global::Program>
{
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder) =>
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Latency:electroco"] = "0",
            ["Latency:aquaco"] = "0",
            ["Latency:topupnet"] = "0",
            ["TopUpNet:CallbackDelayMs"] = "50"
        }));
}

public class MockBillersTests : IClassFixture<MockBillersFactory>, IAsyncLifetime
{
    private readonly HttpClient _client;

    public MockBillersTests(MockBillersFactory factory) => _client = factory.CreateClient();

    public Task InitializeAsync() => _client.PostAsync("/admin/reset", null);

    public Task DisposeAsync() => Task.CompletedTask;

    private static StringContent Soap(string operation) => new(
        $"<soap:Envelope xmlns:soap=\"http://schemas.xmlsoap.org/soap/envelope/\"><soap:Body>{operation}</soap:Body></soap:Envelope>",
        Encoding.UTF8, "text/xml");

    private Task Switch(string biller, object update) => _client.PutAsJsonAsync($"/admin/switches/{biller}", update);

    [Fact]
    public async Task ElectroCo_inquiry_returns_the_bill_amount()
    {
        var body = await _client.GetStringAsync("/electroco/v1/bills/1000001");
        Assert.Contains("350.00", body);
    }

    [Fact]
    public async Task ElectroCo_unknown_meter_is_404()
    {
        var response = await _client.GetAsync("/electroco/v1/bills/9999999");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ElectroCo_same_reference_twice_is_recorded_once()
    {
        var request = new { reference = "R1", meterNumber = "1000001", amount = 350.00m };
        var first = await (await _client.PostAsJsonAsync("/electroco/v1/payments", request)).Content.ReadAsStringAsync();
        var second = await (await _client.PostAsJsonAsync("/electroco/v1/payments", request)).Content.ReadAsStringAsync();

        Assert.Equal(first, second);
        var payments = await _client.GetStringAsync("/admin/payments?biller=electroco");
        Assert.Equal(1, payments.Split("\"reference\"").Length - 1);
    }

    [Fact]
    public async Task ElectroCo_refuse_switch_refuses_payments()
    {
        await Switch("electroco", new { mode = "Refuse" });
        var body = await (await _client.PostAsJsonAsync("/electroco/v1/payments",
            new { reference = "R2", meterNumber = "1000001", amount = 350.00m })).Content.ReadAsStringAsync();
        Assert.Contains("REFUSED", body);
        Assert.Contains("EC-402", body);
    }

    [Fact]
    public async Task ElectroCo_timeout_mode_still_records_the_payment()
    {
        await Switch("electroco", new { mode = "Timeout", timeoutDelayMs = 1500 });
        using var cts = new CancellationTokenSource(300);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _client.PostAsJsonAsync(
            "/electroco/v1/payments", new { reference = "R3", meterNumber = "1000002", amount = 1200.50m }, cts.Token));

        var status = await _client.GetStringAsync("/electroco/v1/payments/R3");
        Assert.Contains("PAID", status);
    }

    [Fact]
    public async Task Down_biller_returns_503_and_other_billers_still_work()
    {
        await Switch("electroco", new { mode = "Down" });

        var electro = await _client.GetAsync("/electroco/v1/bills/1000001");
        var aqua = await _client.PostAsync("/aquaco/soap", Soap("<GetBillRequest><CustomerCode>2000001</CustomerCode></GetBillRequest>"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, electro.StatusCode);
        Assert.Contains("120.75", await aqua.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AquaCo_rejects_payment_above_the_bill()
    {
        var response = await _client.PostAsync("/aquaco/soap", Soap(
            "<SubmitPaymentRequest><CustomerCode>2000001</CustomerCode><PaymentAmount>200.00</PaymentAmount><TxnId>A1</TxnId></SubmitPaymentRequest>"));
        Assert.Contains("A-207", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AquaCo_accepts_exact_payment_and_reports_status()
    {
        await _client.PostAsync("/aquaco/soap", Soap(
            "<SubmitPaymentRequest><CustomerCode>2000001</CustomerCode><PaymentAmount>120.75</PaymentAmount><TxnId>A2</TxnId></SubmitPaymentRequest>"));
        var status = await _client.PostAsync("/aquaco/soap", Soap("<PaymentStatusRequest><TxnId>A2</TxnId></PaymentStatusRequest>"));
        Assert.Contains("<State>PAID</State>", await status.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task TopUpNet_replies_accepted_and_stays_pending_until_a_callback()
    {
        // "never" means no callback is ever scheduled, so this check cannot race
        await Switch("topupnet", new { callbackOutcome = "never" });

        var accepted = await _client.PostAsJsonAsync("/topupnet/topups",
            new { reference = "T1", phoneNumber = "01012345678", amount = 50, callbackUrl = "http://127.0.0.1:1/unreachable" });

        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        Assert.Contains("pending", await _client.GetStringAsync("/topupnet/topups/T1"));
    }

    [Fact]
    public async Task TopUpNet_becomes_success_after_the_callback()
    {
        await _client.PostAsJsonAsync("/topupnet/topups",
            new { reference = "T2", phoneNumber = "01012345678", amount = 50, callbackUrl = "http://127.0.0.1:1/unreachable" });

        var reachedSuccess = await WaitUntilAsync(async () =>
            (await _client.GetStringAsync("/topupnet/topups/T2")).Contains("success"));

        Assert.True(reachedSuccess);
    }

    private static async Task<bool> WaitUntilAsync(Func<Task<bool>> condition, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (await condition())
                return true;
            await Task.Delay(50);
        }
        return false;
    }

    [Fact]
    public async Task Settlement_csv_lists_paid_payments_only()
    {
        await _client.PostAsJsonAsync("/electroco/v1/payments", new { reference = "R9", meterNumber = "1000001", amount = 350.00m });
        await Switch("electroco", new { mode = "Refuse" });
        await _client.PostAsJsonAsync("/electroco/v1/payments", new { reference = "R10", meterNumber = "1000001", amount = 350.00m });

        var csv = await _client.GetStringAsync("/admin/settlement/electroco");
        Assert.Contains("R9,", csv);
        Assert.DoesNotContain("R10,", csv);
    }
}