namespace PayLink.Domain.Wallets;

using PayLink.Domain.Common;

public enum LedgerDirection { Debit, Credit }

public enum BalanceBucket { Available, Held }

public class LedgerEntry
{
    public long EntryId { get; init; }
    public long WalletId { get; init; }
    public LedgerEntryType EntryType { get; init; }
    public LedgerDirection Direction { get; init; }
    public BalanceBucket Bucket { get; init; }
    public Money Amount { get; init; }
    public Money BalanceAfter { get; init; }
    public string ReferenceId { get; init; } = "";
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}