using System.Text.RegularExpressions;

using PayLink.Domain.Wallets;

namespace PayLink.Domain.Accounts;

public enum UserRole
{
    Customer,
    Agent
}

public enum AccountStatus
{
    Active
}

/// <summary>A PayLink user (ER: user_account). A customer also has a <see cref="CustomerProfile"/>.</summary>
public sealed partial class UserAccount
{
    public const int MaxFullNameLength = 100;
    public const int MaxEmailLength = 256;

    public long UserId { get; private set; }
    public UserRole Role { get; private set; }
    public string FullName { get; private set; } = string.Empty;

    /// <summary>Egyptian mobile number in international form, e.g. +201012345678. Unique.</summary>
    public string Phone { get; private set; } = string.Empty;

    public string? Email { get; private set; }
    public AccountStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public CustomerProfile? CustomerProfile { get; private set; }

    private UserAccount() { }

    /// <summary>
    /// FR-1 / US-01: a new customer starts Active with Basic verification.
    /// Throws <see cref="ArgumentException"/> when a detail is invalid.
    /// </summary>
    public static UserAccount RegisterCustomer(string fullName, string phone, string? email, DateTimeOffset now)
    {
        var name = fullName?.Trim() ?? string.Empty;
        if (name.Length == 0)
            throw new ArgumentException("Full name is required.", nameof(fullName));
        if (name.Length > MaxFullNameLength)
            throw new ArgumentException($"Full name must be at most {MaxFullNameLength} characters.", nameof(fullName));

        var normalizedEmail = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        if (normalizedEmail is not null &&
            (normalizedEmail.Length > MaxEmailLength || !EmailPattern().IsMatch(normalizedEmail)))
            throw new ArgumentException("Email is not valid.", nameof(email));

        return new UserAccount
        {
            Role = UserRole.Customer,
            FullName = name,
            Phone = NormalizeEgyptianMobile(phone),
            Email = normalizedEmail,
            Status = AccountStatus.Active,
            CreatedAt = now,
            CustomerProfile = new CustomerProfile(VerificationLevel.Basic)
        };
    }

    /// <summary>
    /// Accepts 01XXXXXXXXX, +201XXXXXXXXX, 00201XXXXXXXXX or 201XXXXXXXXX (spaces and dashes ignored)
    /// for the Egyptian mobile prefixes 010, 011, 012 and 015, and returns +201XXXXXXXXX.
    /// </summary>
    public static string NormalizeEgyptianMobile(string phone)
    {
        var digits = (phone ?? string.Empty).Replace(" ", "").Replace("-", "");

        if (digits.StartsWith('+'))
            digits = digits[1..];
        else if (digits.StartsWith("00", StringComparison.Ordinal))
            digits = digits[2..];

        if (digits.StartsWith("20", StringComparison.Ordinal))
            digits = digits[1..];

        if (!LocalMobilePattern().IsMatch(digits))
            throw new ArgumentException("Phone must be an Egyptian mobile number, e.g. 01012345678.", nameof(phone));

        return "+2" + digits;
    }

    [GeneratedRegex(@"^01[0125]\d{8}$")]
    private static partial Regex LocalMobilePattern();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailPattern();
}

/// <summary>Customer-only data (ER: customer_profile). Its key is the user's id.</summary>
public sealed class CustomerProfile
{
    public long UserId { get; private set; }
    public VerificationLevel VerificationLevel { get; private set; }
    public DateTimeOffset? VerifiedAt { get; private set; }

    private CustomerProfile() { }

    internal CustomerProfile(VerificationLevel level)
    {
        VerificationLevel = level;
    }
}