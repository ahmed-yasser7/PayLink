using PayLink.Domain.Common;
using PayLink.Domain.Payments;

namespace PayLink.Application.Payments;

/// <summary>
/// A request to pay one bill from a wallet (brief section 2.2, FR-9).
/// BillAmount is the amount the inquiry returned; the fee is calculated by PayLink, never sent by the client.
/// </summary>
/// <param name="IdempotencyKey">Sent by the app; the same key twice has the effect of once (FR-10, hard case 1).</param>
/// <param name="InquiryReference">The biller's bill reference from the inquiry, when it gave one.</param>
/// <param name="AgentUserId">Set when an agent pays on behalf of the customer (FR-17).</param>
/// <param name="AgentWalletId">The agent's wallet that receives the commission; null when no agent.</param>
public sealed record PayBillCommand(
    long CustomerUserId,
    long WalletId,
    long ServiceId,
    IReadOnlyDictionary<string, string> Inputs,
    Money BillAmount,
    string IdempotencyKey,
    string? InquiryReference = null,
    long? AgentUserId = null,
    long? AgentWalletId = null);

/// <summary>What the customer is told after a pay request.</summary>
/// <param name="Reference">PayLink's payment reference (also sent to the biller).</param>
/// <param name="CustomerMessage">A full sentence the app can show as is.</param>
/// <param name="IsReplay">True when this is the stored result of an earlier request with the same idempotency key.</param>
public sealed record PayBillResult(
    string Reference,
    PaymentStatus Status,
    Money BillAmount,
    Money Fee,
    Money Total,
    string CustomerMessage,
    bool IsReplay);