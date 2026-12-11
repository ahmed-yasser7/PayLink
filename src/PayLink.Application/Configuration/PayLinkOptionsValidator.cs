using Microsoft.Extensions.Options;

namespace PayLink.Application.Configuration;

/// <summary>
/// Checks the configuration at startup (register with ValidateOnStart) so a bad value stops the app
/// instead of silently charging wrong fees. The most important check: rates must be fractions (0..1),
/// so someone typing 40 instead of 0.40 for the agent commission is caught immediately.
/// </summary>
public sealed class PayLinkOptionsValidator : IValidateOptions<PayLinkOptions>
{
    public ValidateOptionsResult Validate(string? name, PayLinkOptions o)
    {
        var errors = new List<string>();

        // Limits
        if (o.Limits.MinPaymentEgp <= 0) errors.Add("Limits.MinPaymentEgp must be greater than 0.");
        if (o.Limits.MaxPaymentEgp < o.Limits.MinPaymentEgp) errors.Add("Limits.MaxPaymentEgp must be >= MinPaymentEgp.");
        if (o.Limits.DailyLimitBasicEgp <= 0) errors.Add("Limits.DailyLimitBasicEgp must be greater than 0.");
        if (o.Limits.DailyLimitVerifiedEgp < o.Limits.DailyLimitBasicEgp) errors.Add("Limits.DailyLimitVerifiedEgp must be >= DailyLimitBasicEgp.");

        // Fees
        if (o.Fees.ElectricityFixedEgp < 0) errors.Add("Fees.ElectricityFixedEgp must not be negative.");
        if (o.Fees.WaterFixedEgp < 0) errors.Add("Fees.WaterFixedEgp must not be negative.");
        if (!IsFraction(o.Fees.MobileTopUpRate) || o.Fees.MobileTopUpRate == 0)
            errors.Add("Fees.MobileTopUpRate must be a fraction greater than 0 and at most 1 (1.5% = 0.015).");
        if (o.Fees.MobileTopUpMinimumEgp < 0) errors.Add("Fees.MobileTopUpMinimumEgp must not be negative.");
        ValidateTiers(o.Fees.InternetTiers, errors);

        // Promotion (optional)
        if (!string.IsNullOrWhiteSpace(o.Promotion.BillerCode))
        {
            if (o.Promotion.StartDate is null || o.Promotion.EndDate is null)
                errors.Add("Promotion.StartDate and EndDate are required when Promotion.BillerCode is set.");
            else if (o.Promotion.StartDate > o.Promotion.EndDate)
                errors.Add("Promotion.StartDate must not be after EndDate.");
        }

        // Commission
        if (!IsFraction(o.Commission.AgentRate))
            errors.Add("Commission.AgentRate must be a fraction between 0 and 1 (40% = 0.40).");

        // Velocity
        if (o.Velocity.MaxPayments <= 0) errors.Add("Velocity.MaxPayments must be greater than 0.");
        if (o.Velocity.WindowSeconds <= 0) errors.Add("Velocity.WindowSeconds must be greater than 0.");
        if (o.Velocity.BlockMinutes <= 0) errors.Add("Velocity.BlockMinutes must be greater than 0.");

        // Billers, retries, notifications
        if (o.Billers.LiveBillerTimeoutSeconds <= 0) errors.Add("Billers.LiveBillerTimeoutSeconds must be greater than 0.");
        if (o.Retry.UnknownRetryDelaysMinutes.Count == 0 || o.Retry.UnknownRetryDelaysMinutes.Any(m => m <= 0))
            errors.Add("Retry.UnknownRetryDelaysMinutes needs at least one delay, all greater than 0.");
        if (o.Notifications.MaxRetries < 0) errors.Add("Notifications.MaxRetries must not be negative.");

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }

    private static bool IsFraction(decimal rate) => rate >= 0m && rate <= 1m;

    private static void ValidateTiers(List<FeeTierOptions> tiers, List<string> errors)
    {
        if (tiers.Count == 0) { errors.Add("Fees.InternetTiers needs at least one tier."); return; }

        decimal previous = 0m;
        for (var i = 0; i < tiers.Count; i++)
        {
            var tier = tiers[i];
            var isLast = i == tiers.Count - 1;
            if (tier.FeeEgp < 0) errors.Add($"Fees.InternetTiers[{i}].FeeEgp must not be negative.");

            if (isLast)
            {
                if (tier.UpToEgp is not null) errors.Add("The last internet tier must have no UpToEgp (it means 'above').");
            }
            else if (tier.UpToEgp is null || tier.UpToEgp <= previous)
            {
                errors.Add($"Fees.InternetTiers[{i}].UpToEgp must be set and greater than the previous tier.");
            }
            else
            {
                previous = tier.UpToEgp.Value;
            }
        }
    }
}
