namespace PayLink.Domain.Wallets;

public class LedgerEntry
{
    public long EntryId { get; init; }
    public long WalletId { get; init; }
    public LedgerEntryType EntryType { get; init; }
    public decimal Amount { get; init; }
    public string ReferenceId { get; init; } = "";
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}