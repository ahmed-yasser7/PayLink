namespace PayLink.Application.Configuration;

/// <summary>
/// All business-rule numbers (brief section 2.6). They live in configuration, not in code:
/// the classes below deliberately have NO default values, so a missing setting fails validation at startup.
/// Rates are FRACTIONS: 40% = 0.40, 1.5% = 0.015. Money values are EGP decimals.
/// Bound from the "PayLink" section of appsettings.json (see PayLinkOptionsValidator for the rules).
/// FR-24 note: admin edits at runtime are stored in the database (limit_policy, fee_rule) and override these
/// values; this section is the seed/default. Read through IOptionsMonitor so changes apply without redeploy.
/// </summary>
public sealed class PayLinkOptions
{
    public const string SectionName = "PayLink";

    public LimitsOptions Limits { get; set; } = new();
    public FeesOptions Fees { get; set; } = new();
    public PromotionOptions Promotion { get; set; } = new();
    public CommissionOptions Commission { get; set; } = new();
    public VelocityOptions Velocity { get; set; } = new();
    public BillerOptions Billers { get; set; } = new();
    public RetryOptions Retry { get; set; } = new();
    public NotificationOptions Notifications { get; set; } = new();
}

public sealed class LimitsOptions
{
    public decimal DailyLimitBasicEgp { get; set; }      // 5,000
    public decimal DailyLimitVerifiedEgp { get; set; }   // 30,000
    public decimal MinPaymentEgp { get; set; }           // 5
    public decimal MaxPaymentEgp { get; set; }           // 10,000
}

public sealed class FeesOptions
{
    public decimal ElectricityFixedEgp { get; set; }     // 2.50
    public decimal WaterFixedEgp { get; set; }           // 2.50
    public decimal MobileTopUpRate { get; set; }         // 0.015 (1.5%)
    public decimal MobileTopUpMinimumEgp { get; set; }   // 1
    /// <summary>Ordered tiers. All but the last have UpToEgp; the last has UpToEgp = null ("above").</summary>
    public List<FeeTierOptions> InternetTiers { get; set; } = new();
}

public sealed class FeeTierOptions
{
    public decimal? UpToEgp { get; set; }
    public decimal FeeEgp { get; set; }
}

/// <summary>Zero-fee promotion for ONE biller. Disabled when BillerCode is empty. Dates are inclusive.</summary>
public sealed class PromotionOptions
{
    public string? BillerCode { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
}

public sealed class CommissionOptions
{
    public decimal AgentRate { get; set; }               // 0.40 (40% of the service fee)
}

public sealed class VelocityOptions
{
    public int MaxPayments { get; set; }                 // 5 ("more than 5" is blocked)
    public int WindowSeconds { get; set; }               // 60
    public int BlockMinutes { get; set; }                // 10
}

public sealed class BillerOptions
{
    public int LiveBillerTimeoutSeconds { get; set; }    // 10 (then the payment becomes Unknown)
}

public sealed class RetryOptions
{
    /// <summary>Re-query delays for an Unknown payment, in minutes: 1, 5, 15. Then wait for reconciliation.</summary>
    public List<int> UnknownRetryDelaysMinutes { get; set; } = new();
}

public sealed class NotificationOptions
{
    public int MaxRetries { get; set; }                  // 3, then marked undelivered
}
