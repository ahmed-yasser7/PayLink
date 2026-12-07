namespace PayLink.Domain.Wallets;

public class Wallet
{
    public Guid WalletId { get; } = Guid.NewGuid();
    public decimal AvailableBalance { get; private set; }
    public decimal HeldBalance { get; private set; }

    private readonly List<LedgerEntry> _entries = new();
    public IReadOnlyList<LedgerEntry> Entries => _entries;

    public LedgerEntry Credit(decimal amount, LedgerEntryType type, string reference)
{
    var entry = AddEntry(type, amount, reference);
    AvailableBalance += amount;
    return entry;
}

public LedgerEntry HoldFunds(decimal amount, string reference)
{
    if (AvailableBalance < amount)
        throw new InsufficientFundsException(WalletId, amount);

    var entry = AddEntry(LedgerEntryType.Hold, amount, reference);
    AvailableBalance -= amount;
    HeldBalance += amount;
    return entry;
}
public LedgerEntry SettleHold(decimal amount, string reference)
{
    var entry = AddEntry(LedgerEntryType.Settle, amount, reference);
    HeldBalance -= amount;
    return entry;
}

public LedgerEntry ReleaseHold(decimal amount, string reference)
{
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
}