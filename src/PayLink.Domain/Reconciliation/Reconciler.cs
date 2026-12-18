namespace PayLink.Domain.Reconciliation;

using PayLink.Domain.Payments;
// Compares the biller's settlement file with PayLink's payments
// and returns every difference. It only reports; it never changes money.
public static class Reconciler
{
    public static IReadOnlyList<ReconciliationDifference> Compare(
        IEnumerable<SettlementLine> settlement,
        IEnumerable<RecordedPayment> payments)
    {
        var ours = payments.ToDictionary(p => p.Reference);
        var theirs = settlement.ToDictionary(s => s.Reference);
        var differences = new List<ReconciliationDifference>();

        // 1. Walk the biller's file and check each line against our records.
        foreach (var line in theirs.Values)
        {
            if (!ours.TryGetValue(line.Reference, out var payment))
            {
                differences.Add(new(line.Reference, DifferenceKind.MissingAtPayLink,
                    "Biller settled a payment PayLink has no record of"));
            }
            else if (payment.Status != PaymentStatus.Completed)
            {
                differences.Add(new(line.Reference, DifferenceKind.NotCompletedButSettled,
                    $"Biller settled it but PayLink status is {payment.Status}"));
            }
            else if (payment.Amount != line.Amount)
            {
                differences.Add(new(line.Reference, DifferenceKind.AmountMismatch,
                    "Settled amount differs from PayLink amount"));
            }
        }

        // 2. Completed payments the biller never settled.
        foreach (var payment in ours.Values)
        {
            if (payment.Status == PaymentStatus.Completed && !theirs.ContainsKey(payment.Reference))
            {
                differences.Add(new(payment.Reference, DifferenceKind.MissingAtBiller,
                    "PayLink completed it but the biller did not settle it"));
            }
        }

        return differences;
    }
}