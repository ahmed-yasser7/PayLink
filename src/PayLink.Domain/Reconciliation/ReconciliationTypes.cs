using PayLink.Domain.Common;
using PayLink.Domain.Payments;

namespace PayLink.Domain.Reconciliation;

// One row of the biller's settlement file: "we received this payment".
public sealed record SettlementLine(string Reference, Money Amount);

// What PayLink has recorded for a payment.
public sealed record RecordedPayment(string Reference, PaymentStatus Status, Money Amount);

public enum DifferenceKind
{
    MissingAtPayLink,        // biller has it, we don't
    MissingAtBiller,         // we say Completed, biller doesn't have it
    AmountMismatch,          // both have it, amounts differ
    NotCompletedButSettled   // biller has it, our status isn't Completed (hard case #7: Failed)
}

// One line of the difference report.
public sealed record ReconciliationDifference(string Reference, DifferenceKind Kind, string Detail);