using PayLink.Application.Billers;
using PayLink.Application.Fees;
using PayLink.Application.Fraud;
using PayLink.Application.Wallets;

namespace PayLink.Application.Payments;

/// <summary>
/// Orchestrates one bill payment (brief section 2.2): idempotency, fee, fraud checks, wallet hold,
/// biller call, and the result. Every state change goes through the Payment state machine.
/// </summary>
public sealed class PayBillService(
    IPaymentRepository payments,
    IServiceLookupPort services,
    IFeeCalculator fees,
    IFraudRule fraudChain,
    IWalletService wallets,
    IBillerAdapterFactory billers,
    IPaymentReferenceGenerator references,
    TimeProvider clock)
{
    private readonly IPaymentRepository _payments = payments;
    private readonly IServiceLookupPort _services = services;
    private readonly IFeeCalculator _fees = fees;
    private readonly IFraudRule _fraudChain = fraudChain;
    private readonly IWalletService _wallets = wallets;
    private readonly IBillerAdapterFactory _billers = billers;
    private readonly IPaymentReferenceGenerator _references = references;
    private readonly TimeProvider _clock = clock;

    public Task<PayBillResult> PayAsync(PayBillCommand command, CancellationToken ct = default)
    {
        throw new NotImplementedException();
    }
}