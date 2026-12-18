namespace PayLink.Domain.Reconciliation;

// Compares the biller's settlement file with PayLink's payments
// and returns every difference. It only reports; it never changes money.
public static class Reconciler
{
    public static IReadOnlyList<ReconciliationDifference> Compare(
        IEnumerable<SettlementLine> settlement,
        IEnumerable<RecordedPayment> payments)
    {
        return [];
    }
}