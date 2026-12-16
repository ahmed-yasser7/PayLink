using Microsoft.AspNetCore.Mvc;

using PayLink.Application.Payments;

namespace PayLink.API.Callbacks;

public static class TopUpNetCallbackEndpoints
{
    private sealed record TopUpNetCallbackRequest(
        string? Reference,
        string? Status,
        string? TransactionId,
        string? Reason);

    public static IEndpointRouteBuilder MapTopUpNetCallback(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/callbacks/topupnet", HandleAsync);
        return app;
    }

    private static async Task<IResult> HandleAsync(
        TopUpNetCallbackRequest? request,
        [FromServices] IPaymentResolver resolver,
        [FromServices] ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        if (request is null ||
            string.IsNullOrWhiteSpace(request.Reference) ||
            string.IsNullOrWhiteSpace(request.Status))
        {
            return Results.BadRequest(new { error = "Invalid callback payload" });
        }

        ResolutionOutcome outcome;
        if (string.Equals(request.Status, "success", StringComparison.OrdinalIgnoreCase))
        {
            outcome = ResolutionOutcome.BillerPaid;
        }
        else if (string.Equals(request.Status, "failed", StringComparison.OrdinalIgnoreCase))
        {
            outcome = ResolutionOutcome.BillerFailed;
        }
        else
        {
            return Results.BadRequest(new { error = "Unknown callback status" });
        }

        var externalEventId = string.IsNullOrWhiteSpace(request.TransactionId)
            ? request.Reference
            : request.TransactionId;

        var reason = outcome == ResolutionOutcome.BillerFailed
            ? (string.IsNullOrWhiteSpace(request.Reason) ? "Biller rejected" : request.Reason)
            : null;

        var command = new ResolvePaymentCommand(
            request.Reference,
            outcome,
            ResolutionSource.Callback,
            externalEventId,
            reason);

        var result = await resolver.ResolveAsync(command, ct);
        var logger = loggerFactory.CreateLogger("PayLink.API.Callbacks.TopUpNet");

        switch (result.Status)
        {
            case ResolveStatus.Applied:
                logger.LogInformation(
                    "Applied TopUpNet callback for {PaymentReference} with outcome {Outcome}",
                    request.Reference,
                    outcome);
                return Results.Ok(new { status = "applied" });

            case ResolveStatus.AlreadyFinal:
                logger.LogInformation(
                    "Ignored duplicate or already-final TopUpNet callback for {PaymentReference}",
                    request.Reference);
                return Results.Ok(new { status = "ignored" });

            case ResolveStatus.InvalidTransition:
                logger.LogWarning(
                    "Ignored TopUpNet callback for {PaymentReference} due to invalid state transition",
                    request.Reference);
                return Results.Ok(new { status = "ignored" });

            case ResolveStatus.PaymentNotFound:
                logger.LogWarning(
                    "Received TopUpNet callback for unknown reference {PaymentReference}",
                    request.Reference);
                return Results.NotFound(new { error = "Payment not found" });

            default:
                logger.LogWarning(
                    "Unhandled TopUpNet callback resolution status {ResolveStatus} for {PaymentReference}",
                    result.Status,
                    request.Reference);
                return Results.Ok(new { status = "ignored" });
        }
    }
}
