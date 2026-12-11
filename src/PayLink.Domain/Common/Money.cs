using System.Globalization;

namespace PayLink.Domain.Common;

/// <summary>
/// Exact money amount in EGP. Always stored as decimal with 2 places (never float/double).
/// Rounding rule: away from zero. Amounts are rounded when created and after every operation.
/// ElectroCo API v2 uses piasters (1 EGP = 100 piasters); use FromPiasters/ToPiasters ONLY in that adapter.
/// </summary>
public readonly record struct Money : IComparable<Money>
{
    public decimal Amount { get; }
    public string Currency => "EGP";

    private Money(decimal amount) =>
        Amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    public static Money Zero => new(0m);
    public static Money Egp(decimal amount) => new(amount);
    public static Money FromPiasters(long piasters) => new(piasters / 100m);

    public bool IsZero => Amount == 0m;
    public bool IsNegative => Amount < 0m;

    public long ToPiasters() => decimal.ToInt64(Amount * 100m);

    /// <summary>rate is a fraction: 1.5% = 0.015, 40% = 0.40.</summary>
    public Money Percent(decimal rate) => new(Amount * rate);

    public static Money Min(Money a, Money b) => a <= b ? a : b;
    public static Money Max(Money a, Money b) => a >= b ? a : b;

    public static Money operator +(Money a, Money b) => new(a.Amount + b.Amount);
    public static Money operator -(Money a, Money b) => new(a.Amount - b.Amount);
    public static bool operator <(Money a, Money b) => a.Amount < b.Amount;
    public static bool operator >(Money a, Money b) => a.Amount > b.Amount;
    public static bool operator <=(Money a, Money b) => a.Amount <= b.Amount;
    public static bool operator >=(Money a, Money b) => a.Amount >= b.Amount;

    public int CompareTo(Money other) => Amount.CompareTo(other.Amount);

    public override string ToString() =>
        $"{Amount.ToString("F2", CultureInfo.InvariantCulture)} {Currency}";
}
