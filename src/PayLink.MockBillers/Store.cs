using System.Collections.Concurrent;

namespace PayLink.MockBillers;

/// <param name="Status">paid | refused | pending</param>
public sealed record PaymentRecord(
    string Biller,
    string Reference,
    string Account,
    decimal Amount,
    string Status,
    string? TransactionId,
    string? RefusalCode,
    DateTimeOffset At);

/// <summary>In-memory state of the mock billers: bills they can answer and payments they received.</summary>
public sealed class MockStore
{
    private readonly ConcurrentDictionary<string, decimal> _bills = new();
    private readonly ConcurrentDictionary<string, PaymentRecord> _payments = new();

    public MockStore() => Seed();

    private static string Key(string biller, string id) => $"{biller}:{id}";

    private void Seed()
    {
        SetBill("electroco", "1000001", 350.00m);
        SetBill("electroco", "1000002", 1200.50m);
        SetBill("electroco", "1000003", 75.25m);
        SetBill("aquaco", "2000001", 120.75m);
        SetBill("aquaco", "2000002", 89.10m);
    }

    public void Reset()
    {
        _bills.Clear();
        _payments.Clear();
        Seed();
    }

    public void SetBill(string biller, string account, decimal amount) =>
        _bills[Key(biller, account)] = amount;

    public bool TryGetBill(string biller, string account, out decimal amount) =>
        _bills.TryGetValue(Key(biller, account), out amount);

    public PaymentRecord? FindPayment(string biller, string reference) =>
        _payments.GetValueOrDefault(Key(biller, reference));

    /// <summary>Idempotency: the first record for a reference wins, later calls get the same one.</summary>
    public PaymentRecord GetOrAddPayment(string biller, string reference, Func<PaymentRecord> create) =>
        _payments.GetOrAdd(Key(biller, reference), _ => create());

    public void UpsertPayment(PaymentRecord record) =>
        _payments[Key(record.Biller, record.Reference)] = record;

    public IReadOnlyList<PaymentRecord> Payments(string? biller = null) =>
        _payments.Values
            .Where(p => biller is null || p.Biller == biller)
            .OrderBy(p => p.At)
            .ToList();
}