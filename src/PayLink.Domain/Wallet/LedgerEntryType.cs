namespace PayLink.Domain.Wallets;

public enum LedgerEntryType
{
    TopUp,            // customer adds money
    Hold,             // reserve money for a payment
    Capture,          // a hold becomes a final charge (was Settle)
    Release,          // payment failed, give the reserved money back
    FeeIncome,        // money received as a fee for a payment
    AgentCommission,  // money paid to an agent for a payment
    Refund            // money returned after a failed payment
}