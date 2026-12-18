using PayLink.Domain.Payments;

namespace PayLink.UnitTests.Payments.PayBill;

/// <summary>
/// A customer may pay only from their own wallet (decision with C, 18 Dec). The wallet's owner is read
/// from the Wallet module (read only); money still moves only through IWalletService (ADR-002).
/// A refused attempt is recorded as Rejected, nothing is held, the biller is never called,
/// and the fraud chain does not run (so someone else's wallet id cannot trip the customer's velocity block).
/// </summary>
public class PayBillWalletOwnershipTests
{
    private const long SomeoneElsesWalletId = 71;
    private const long SomeoneElseId = 8;
    private const long MissingWalletId = 999;

    [Fact]
    public async Task WalletOwnedBySomeoneElse_PaymentIsRejected_NothingHeld_BillerNotCalled()
    {
        var bed = new PayBillTestBed();
        bed.WalletRecords.Add(SomeoneElsesWalletId, SomeoneElseId);
        var command = PayBillTestBed.ElectricityBill() with { WalletId = SomeoneElsesWalletId };

        var result = await bed.CreateService().PayAsync(command);

        Assert.Equal(PaymentStatus.Rejected, result.Status);
        Assert.Contains("wallet", result.CustomerMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(bed.Wallets.Holds);
        Assert.Empty(bed.Biller.PayRequests);
    }

    [Fact]
    public async Task WalletOwnedBySomeoneElse_FraudChainDoesNotRun()
    {
        var bed = new PayBillTestBed();
        bed.WalletRecords.Add(SomeoneElsesWalletId, SomeoneElseId);
        var command = PayBillTestBed.ElectricityBill() with { WalletId = SomeoneElsesWalletId };

        await bed.CreateService().PayAsync(command);

        Assert.Empty(bed.Fraud.Checked);
    }

    [Fact]
    public async Task WalletOwnedBySomeoneElse_TheAttemptIsRecordedAsRejectedWithTheReason()
    {
        var bed = new PayBillTestBed();
        bed.WalletRecords.Add(SomeoneElsesWalletId, SomeoneElseId);
        var command = PayBillTestBed.ElectricityBill() with { WalletId = SomeoneElsesWalletId };

        var result = await bed.CreateService().PayAsync(command);

        var saved = Assert.Single(bed.Payments.Saved);
        Assert.Equal(PaymentStatus.Rejected, saved.Status);
        Assert.Equal(result.CustomerMessage, saved.History[^1].Reason);
    }

    [Fact]
    public async Task WalletDoesNotExist_PaymentIsRejected_NothingHeld()
    {
        var bed = new PayBillTestBed();
        var command = PayBillTestBed.ElectricityBill() with { WalletId = MissingWalletId };

        var result = await bed.CreateService().PayAsync(command);

        Assert.Equal(PaymentStatus.Rejected, result.Status);
        Assert.Contains("wallet", result.CustomerMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(bed.Wallets.Holds);
        Assert.Empty(bed.Biller.PayRequests);
    }

    [Fact]
    public async Task AgentPaysFromTheCustomersWallet_IsAllowed()
    {
        // FR-17: the agent is only the actor; the money still comes from the customer's own wallet.
        var bed = new PayBillTestBed();
        var command = PayBillTestBed.ElectricityBill() with { AgentUserId = 900, AgentWalletId = 9000 };

        var result = await bed.CreateService().PayAsync(command);

        Assert.Equal(PaymentStatus.Completed, result.Status);
    }

    [Fact]
    public async Task AgentPaysFromTheAgentsOwnWallet_IsRejected()
    {
        // The paying wallet must belong to the CUSTOMER, even when an agent sends the request.
        var bed = new PayBillTestBed();
        bed.WalletRecords.Add(9000, 900);
        var command = PayBillTestBed.ElectricityBill() with { WalletId = 9000, AgentUserId = 900, AgentWalletId = 9000 };

        var result = await bed.CreateService().PayAsync(command);

        Assert.Equal(PaymentStatus.Rejected, result.Status);
        Assert.Empty(bed.Wallets.Holds);
    }
}