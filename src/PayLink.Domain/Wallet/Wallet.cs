namespace PayLink.Domain.Wallets;

public class Wallet
{
    public Guid WalletId { get; } = Guid.NewGuid();
    public Guid OwnerAccountId { get; init; }
    public decimal AvailableBalance { get; private set; }
    public decimal HeldBalance { get; private set; }

    private readonly List<LedgerEntry> _entries = new();
    public IReadOnlyList<LedgerEntry> Entries => _entries;

    public LedgerEntry Credit(decimal amount, LedgerEntryType type, string reference)
    {
        RequirePositive(amount);
        var entry = AddEntry(type, amount, reference);
        AvailableBalance += amount;
        return entry;
    }

    public LedgerEntry HoldFunds(decimal amount, string reference)
    {
        RequirePositive(amount);
        var existing = Find(LedgerEntryType.Hold, reference);
        if (existing is not null)
            return existing;
        if (AvailableBalance < amount)
            throw new InsufficientFundsException(WalletId, amount);

        var entry = AddEntry(LedgerEntryType.Hold, amount, reference);
        AvailableBalance -= amount;
        HeldBalance += amount;
        return entry;
    }
    public LedgerEntry SettleHold(decimal amount, string reference)
    {
        RequirePositive(amount);
        RequireOpenHold(amount, reference);
        var entry = AddEntry(LedgerEntryType.Settle, amount, reference);
        HeldBalance -= amount;
        return entry;
    }

    public LedgerEntry ReleaseHold(decimal amount, string reference)
    {
        RequirePositive(amount);
        RequireOpenHold(amount, reference);
        var entry = AddEntry(LedgerEntryType.Release, amount, reference);
        HeldBalance -= amount;
        AvailableBalance += amount;
        return entry;
    }
    private LedgerEntry AddEntry(LedgerEntryType type, decimal amount, string reference)
    {
        var entry = new LedgerEntry
        {
            WalletId = WalletId,
            EntryType = type,
            Amount = amount,
            ReferenceId = reference
        };

        _entries.Add(entry);
        return entry;
    }
    private LedgerEntry? Find(LedgerEntryType type, string reference)
    {
        return _entries.FirstOrDefault(e => e.EntryType == type && e.ReferenceId == reference);
    }
    private void RequireOpenHold(decimal amount, string reference)
    {
        var hold = Find(LedgerEntryType.Hold, reference);

        if (hold is null)
            throw new InvalidOperationException($"No hold found for {reference}");

        if (hold.Amount != amount)
            throw new InvalidOperationException($"Hold {reference} is for {hold.Amount}, not {amount}");

        if (Find(LedgerEntryType.Settle, reference) is not null ||
            Find(LedgerEntryType.Release, reference) is not null)
            throw new InvalidOperationException($"Hold {reference} is already closed");
    }
    private static void RequirePositive(decimal amount)
    {
        if (amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be positive");
    }
}