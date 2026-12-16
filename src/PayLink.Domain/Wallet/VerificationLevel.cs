namespace PayLink.Domain.Wallets;

/// <summary>Customer verification level (brief 2.6: basic 5,000 / verified 30,000 EGP per day).</summary>
public enum VerificationLevel
{
    Basic,
    Verified
}