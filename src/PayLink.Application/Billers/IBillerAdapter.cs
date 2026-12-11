using PayLink.Domain.Common;

namespace PayLink.Application.Billers;

/// <summary>
/// Contract that hides one biller's protocol and format (Adapter pattern). Owned by B, implemented by A.
/// One implementation per biller: ElectroCo (REST/JSON), AquaCo (XML), TopUpNet (async REST/JSON).
/// The rest of the system sees only these types, so a new biller or ElectroCo API v2 changes only an adapter.
///
/// Rules every implementation must follow:
///  - Amounts in and out are Money (pounds). Biller-specific units (piasters) are converted INSIDE the adapter.
///  - Biller error codes are mapped to BillerRefusalReason; raw codes go into RawCode for logs only.
///  - The adapter enforces the biller timeout from configuration (10 s for live billers) and RETURNS
///    TimedOut instead of throwing. A network error after the request may have been sent is also TimedOut,
///    because the biller might have received it; the payment must become Unknown, never Failed.
///  - Business outcomes are returned as statuses; exceptions are only for programming errors.
///  - The payment reference is the idempotency key sent to the biller.
/// </summary>
public interface IBillerAdapter
{
    /// <summary>Asks the biller what the customer owes. Nothing is charged.</summary>
    Task<InquiryResult> InquireAsync(InquiryRequest request, CancellationToken ct = default);

    /// <summary>Sends the payment. Only the BILL amount is sent to the biller; the fee stays in PayLink.</summary>
    Task<BillerPaymentResult> PayAsync(BillerPaymentRequest request, CancellationToken ct = default);

    /// <summary>Asks the biller about an earlier payment (used by the Unknown retries).</summary>
    Task<BillerStatusResult> QueryStatusAsync(string paymentReference, CancellationToken ct = default);
}

/// <summary>Factory pattern: returns the adapter for a biller code. Null when the biller has no adapter.</summary>
public interface IBillerAdapterFactory
{
    IBillerAdapter? GetAdapter(string billerCode);
}

// ---------- Inquiry ----------

/// <param name="Inputs">Fields the service requires, by key (e.g. "meterNumber", "phoneNumber").</param>
public sealed record InquiryRequest(long ServiceId, IReadOnlyDictionary<string, string> Inputs);

public enum InquiryStatus
{
    Found,
    BillNotFound,
    NothingDue,
    Unavailable     // timeout or biller error: tell the customer to try later, nothing was charged
}

/// <param name="BillAmount">Amount due in EGP. Zero when not Found.</param>
/// <param name="BillerReference">Biller's own reference for this bill, if any.</param>
public sealed record InquiryResult(InquiryStatus Status, Money BillAmount, string? BillerReference);

// ---------- Payment ----------

/// <param name="PaymentReference">PayLink's unique reference; sent to the biller as the idempotency key.</param>
/// <param name="BillAmount">Bill amount only (fee excluded).</param>
public sealed record BillerPaymentRequest(
    string PaymentReference,
    long ServiceId,
    IReadOnlyDictionary<string, string> Inputs,
    Money BillAmount,
    string? InquiryReference);

public enum BillerPaymentStatus
{
    Paid,       // biller confirmed
    Refused,    // biller refused; see Reason
    Pending,    // accepted, final result arrives later (TopUpNet callback, NetCo batch)
    TimedOut    // no answer in time (or uncertain): payment becomes Unknown
}

public enum BillerRefusalReason
{
    InvalidAccount,
    AmountExceedsBill,   // e.g. AquaCo rejects payments above the bill amount
    BillAlreadyPaid,
    BillerRejected,
    Other
}

/// <param name="BillerTransactionRef">Biller's reference for the payment, when given.</param>
/// <param name="Reason">Set only when Refused. Shown to the customer in the failure SMS.</param>
/// <param name="RawCode">Biller's original error code or message, for logs and support only.</param>
public sealed record BillerPaymentResult(
    BillerPaymentStatus Status,
    string? BillerTransactionRef,
    BillerRefusalReason? Reason,
    string? RawCode);

// ---------- Status query ----------

public enum BillerStatusKind
{
    Paid,
    Refused,
    StillPending,
    NotFound,       // biller has no record of this reference
    Unavailable     // could not get an answer; keep Unknown and retry later
}

public sealed record BillerStatusResult(BillerStatusKind Status, BillerRefusalReason? Reason, string? RawCode);
