namespace PayLink.Domain.Wallets;

using PayLink.Domain.Common;
public class Wallet
{
    public long WalletId { get; init; }
    public long OwnerAccountId { get; init; }
    public WalletOwnerType OwnerType { get; init; }
    public Money AvailableBalance { get; private set; }
    public Money HeldBalance { get; private set; }

    private readonly List<LedgerEntry> _entries = new();
    public IReadOnlyList<LedgerEntry> Entries => _entries;

    public IReadOnlyList<LedgerEntry> Credit(Money amount, LedgerEntryType type, string reference)
    {
        RequirePositive(amount);

        return new[] { Post(type, LedgerDirection.Credit, BalanceBucket.Available, amount, reference) };
    }
    public IReadOnlyList<LedgerEntry> Debit(Money amount, LedgerEntryType type, string reference)
    {
        RequirePositive(amount);

        if (AvailableBalance < amount)
            throw new InsufficientFundsException(WalletId, amount);

        return new[] { Post(type, LedgerDirection.Debit, BalanceBucket.Available, amount, reference) };
    }

    public IReadOnlyList<LedgerEntry> HoldFunds(Money amount, string reference)
    {
        RequirePositive(amount);

        var existing = _entries
            .Where(e => e.EntryType == LedgerEntryType.Hold && e.ReferenceId == reference)
            .ToList();

        if (existing.Count > 0)
            return existing;

        if (AvailableBalance < amount)
            throw new InsufficientFundsException(WalletId, amount);

        return new[]
        {
        Post(LedgerEntryType.Hold, LedgerDirection.Debit, BalanceBucket.Available, amount, reference),
        Post(LedgerEntryType.Hold, LedgerDirection.Credit, BalanceBucket.Held, amount, reference)
    };
    }
    public IReadOnlyList<LedgerEntry> ReleaseHold(Money amount, string reference)
    {
        RequirePositive(amount);
        RequireOpenHold(amount, reference);

        return new[]
        {
        Post(LedgerEntryType.Release, LedgerDirection.Debit, BalanceBucket.Held, amount, reference),
        Post(LedgerEntryType.Release, LedgerDirection.Credit, BalanceBucket.Available, amount, reference)
    };
    }


    public IReadOnlyList<LedgerEntry> SettleHold(Money amount, string reference)
    {
        RequirePositive(amount);
        RequireOpenHold(amount, reference);

        return new[]
        {
        Post(LedgerEntryType.Capture, LedgerDirection.Debit, BalanceBucket.Held, amount, reference)
    };
    }
    public bool HasEntry(LedgerEntryType type, string reference)
    {
        return Find(type, reference) is not null;
    }

    public Money? OpenHoldAmount(string reference)
    {
        var hold = Find(LedgerEntryType.Hold, reference);

        if (hold is null ||
            HasEntry(LedgerEntryType.Capture, reference) ||
            HasEntry(LedgerEntryType.Release, reference))
            return null;

        return hold.Amount;
    }

    private LedgerEntry Post(LedgerEntryType type, LedgerDirection direction,
    BalanceBucket bucket, Money amount, string reference)
    {
        var current = bucket == BalanceBucket.Available ? AvailableBalance : HeldBalance;
        var after = direction == LedgerDirection.Credit ? current + amount : current - amount;

        if (bucket == BalanceBucket.Available)
            AvailableBalance = after;
        else
            HeldBalance = after;

        var entry = new LedgerEntry
        {
            WalletId = WalletId,
            EntryType = type,
            Direction = direction,
            Bucket = bucket,
            Amount = amount,
            BalanceAfter = after,
            ReferenceId = reference
        };

        _entries.Add(entry);
        return entry;
    }
    private LedgerEntry? Find(LedgerEntryType type, string reference)
    {
        return _entries.FirstOrDefault(e => e.EntryType == type && e.ReferenceId == reference);
    }
    private void RequireOpenHold(Money amount, string reference)
    {
        var hold = Find(LedgerEntryType.Hold, reference);

        if (hold is null)
            throw new InvalidOperationException($"No hold found for {reference}");

        if (hold.Amount != amount)
            throw new InvalidOperationException($"Hold {reference} is for {hold.Amount}, not {amount}");

        if (Find(LedgerEntryType.Capture, reference) is not null ||
            Find(LedgerEntryType.Release, reference) is not null)
            throw new InvalidOperationException($"Hold {reference} is already closed");
    }
    private static void RequirePositive(Money amount)
    {
        if (amount <= Money.Zero)
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be positive");
    }
}