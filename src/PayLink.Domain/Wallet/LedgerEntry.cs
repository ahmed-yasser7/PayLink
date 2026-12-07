namespace PayLink.Domain.Wallets;

public enum LedgerEntryType
{
    TopUp,    // customer adds money
    Refund,   // money returned after a failed payment
    Hold,     // reserve money for a payment
    Release,  // payment failed, give the reserved money back
    Settle    // payment completed, the reserved money is spent
}

public class LedgerEntry
{
    public Guid EntryId { get; init; } = Guid.NewGuid();
    public Guid WalletId { get; init; }
    public LedgerEntryType EntryType { get; init; }
    public decimal Amount { get; init; }
    public string ReferenceId { get; init; } = "";
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}