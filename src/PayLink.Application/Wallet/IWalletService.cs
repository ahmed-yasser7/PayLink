using PayLink.Domain.Common;

namespace PayLink.Application.Wallet;

/// <summary>
/// Public contract of the Accounts and Wallet module (ADR-002, ADR-003).
/// Payment Processing must use ONLY this interface to move money; it never writes wallet or ledger tables.
///
/// Rules every implementation must follow:
///  - Every balance change creates a ledger entry (FR-5); balances are never overwritten.
///  - A hold is identified by the payment reference. Calling the same operation twice with the same
///    reference has the effect of calling it once (returns AlreadyApplied) - needed for retries,
///    duplicate callbacks and broker redelivery.
///  - Settle (capture + fee income + agent commission) is ONE atomic transaction.
///  - Concurrent operations on one wallet must never make the available balance negative.
///  - Operations never throw for business outcomes; they return a status.
/// </summary>
public interface IWalletService
{
    Task<WalletBalance?> GetBalanceAsync(long walletId, CancellationToken ct = default);

    /// <summary>Moves total from available to held. Fails with InsufficientFunds if available &lt; total.</summary>
    Task<WalletOperationResult> HoldFundsAsync(HoldRequest request, CancellationToken ct = default);

    /// <summary>Hold becomes a final charge; fee income and agent commission are posted in the same transaction.</summary>
    Task<WalletOperationResult> SettleHoldAsync(SettleRequest request, CancellationToken ct = default);

    /// <summary>Returns the held money to available (payment failed or refunded).</summary>
    Task<WalletOperationResult> ReleaseHoldAsync(ReleaseRequest request, CancellationToken ct = default);

    /// <summary>Adds money to available (top-up, agent commission). Used by top-ups and refunds after capture.</summary>
    Task<WalletOperationResult> CreditAsync(CreditRequest request, CancellationToken ct = default);
}

public sealed record WalletBalance(long WalletId, Money Available, Money Held);

/// <param name="PaymentReference">Unique payment reference; also the idempotency key for the hold.</param>
public sealed record HoldRequest(long WalletId, Money Total, string PaymentReference, long ActorUserId);

/// <param name="Total">Bill amount + fee; must equal the amount held.</param>
/// <param name="Fee">Service fee the customer was charged.</param>
/// <param name="AgentWalletId">Null when no agent was involved.</param>
/// <param name="AgentCommission">Zero when no agent was involved.</param>
public sealed record SettleRequest(
    long WalletId,
    string PaymentReference,
    Money Total,
    Money Fee,
    long? AgentWalletId,
    Money AgentCommission,
    long ActorUserId);

public sealed record ReleaseRequest(long WalletId, string PaymentReference, string Reason, long ActorUserId);

public sealed record CreditRequest(
    long WalletId,
    Money Amount,
    LedgerEntryType EntryType,
    string Reference,
    string Reason,
    long ActorUserId);

public enum LedgerEntryType
{
    TopUp,
    Hold,
    Capture,
    Release,
    FeeIncome,
    AgentCommission,
    Refund
}

public enum WalletOperationStatus
{
    Succeeded,
    AlreadyApplied,     // same reference seen before: nothing changed, original result stands
    InsufficientFunds,
    WalletNotFound,
    HoldNotFound,       // settle/release with no matching hold
    InvalidAmount       // zero/negative amount or total does not match the hold
}

/// <param name="LedgerEntryIds">Ids of the ledger entries written by this call (empty when nothing changed).</param>
public sealed record WalletOperationResult(WalletOperationStatus Status, IReadOnlyList<long> LedgerEntryIds)
{
    public bool IsSuccess => Status is WalletOperationStatus.Succeeded or WalletOperationStatus.AlreadyApplied;
}
