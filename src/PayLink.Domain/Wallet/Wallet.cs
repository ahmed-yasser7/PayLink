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
        var entry = new LedgerEntry
        {
            WalletId = WalletId,
            EntryType = type,
            Amount = amount,
            ReferenceId = reference
        };

        _entries.Add(entry);
        AvailableBalance += amount;

        return entry;
    }

    public LedgerEntry HoldFunds(decimal amount, string reference)
{
    if (AvailableBalance < amount)
        throw new InsufficientFundsException(WalletId, amount);

    var entry = new LedgerEntry
    {
        WalletId = WalletId,
        EntryType = LedgerEntryType.Hold,
        Amount = amount,
        ReferenceId = reference
    };

    _entries.Add(entry);
    AvailableBalance -= amount;
    HeldBalance += amount;

    return entry;
}
}