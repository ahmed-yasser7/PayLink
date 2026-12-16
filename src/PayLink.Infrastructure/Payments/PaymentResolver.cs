using Microsoft.Extensions.Logging;

using PayLink.Application.Payments;
using PayLink.Domain.Payments;

namespace PayLink.Infrastructure.Payments;

/// <summary>Applies a biller outcome to a waiting payment. Never touches the wallet.</summary>
public sealed class PaymentResolver(
    IPaymentRepository repository,
    TimeProvider clock,
    ILogger<PaymentResolver> logger) : IPaymentResolver
{
    private const int MaxAttempts = 2;

    public async Task<ResolveResult> ResolveAsync(ResolvePaymentCommand command, CancellationToken ct = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            var payment = await repository.GetByReferenceAsync(command.PaymentReference, ct);
            if (payment is null)
            {
                logger.LogWarning("Payment {PaymentReference} not found", command.PaymentReference);
                return new ResolveResult(ResolveStatus.PaymentNotFound);
            }

            if (payment.Status is PaymentStatus.Completed or PaymentStatus.Rejected or PaymentStatus.Refunded)
            {
                logger.LogInformation(
                    "Payment {PaymentReference} is already final ({Status}); ignored", command.PaymentReference, payment.Status);
                return new ResolveResult(ResolveStatus.AlreadyFinal);
            }

            // A refused transition adds no history record.
            var before = payment.History.Count;
            var now = clock.GetUtcNow();
            if (command.Outcome == ResolutionOutcome.BillerPaid)
            {
                payment.ApplyBillerSuccess(now);
            }
            else
            {
                payment.ApplyBillerRefusal(command.Reason ?? "The biller refused the payment.", now);
            }

            if (payment.History.Count == before)
            {
                logger.LogWarning(
                    "Payment {PaymentReference} cannot apply {Outcome} in state {Status}",
                    command.PaymentReference, command.Outcome, payment.Status);
                return new ResolveResult(ResolveStatus.InvalidTransition);
            }

            try
            {
                await repository.SaveChangesAsync(ct);
                logger.LogInformation(
                    "Payment {PaymentReference} resolved to {Status} by {Source}",
                    command.PaymentReference, payment.Status, command.Source);
                return new ResolveResult(ResolveStatus.Applied);
            }
            catch (PaymentConcurrencyException) when (attempt < MaxAttempts)
            {
                logger.LogInformation(
                    "Payment {PaymentReference} changed concurrently; retrying", command.PaymentReference);
            }
        }
    }
}