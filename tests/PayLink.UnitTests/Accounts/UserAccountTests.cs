using PayLink.Domain.Accounts;
using PayLink.Domain.Wallets;

namespace PayLink.UnitTests.Accounts;

public class UserAccountTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void RegisterCustomer_CreatesActiveCustomerWithBasicVerification()
    {
        var account = UserAccount.RegisterCustomer("  Mona Adel ", "01012345678", "mona@example.com", Now);

        Assert.Equal(UserRole.Customer, account.Role);
        Assert.Equal(AccountStatus.Active, account.Status);
        Assert.Equal("Mona Adel", account.FullName);
        Assert.Equal("+201012345678", account.Phone);
        Assert.Equal("mona@example.com", account.Email);
        Assert.Equal(Now, account.CreatedAt);
        Assert.NotNull(account.CustomerProfile);
        Assert.Equal(VerificationLevel.Basic, account.CustomerProfile.VerificationLevel);
        Assert.Null(account.CustomerProfile.VerifiedAt);
    }

    [Theory]
    [InlineData("01012345678")]
    [InlineData("+201012345678")]
    [InlineData("00201012345678")]
    [InlineData("201012345678")]
    [InlineData("010 1234-5678")]
    public void NormalizeEgyptianMobile_AcceptsLocalAndInternationalForms(string input)
    {
        Assert.Equal("+201012345678", UserAccount.NormalizeEgyptianMobile(input));
    }

    [Theory]
    [InlineData("")]
    [InlineData("0101234567")]     // too short
    [InlineData("010123456789")]   // too long
    [InlineData("01312345678")]    // 013 is not a mobile prefix
    [InlineData("0221234567")]     // Cairo landline
    [InlineData("+441012345678")]  // not Egypt
    public void RegisterCustomer_RejectsInvalidPhone(string phone)
    {
        var ex = Assert.Throws<ArgumentException>(() => UserAccount.RegisterCustomer("Mona", phone, null, Now));
        Assert.Equal("phone", ex.ParamName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void RegisterCustomer_RejectsMissingName(string name)
    {
        var ex = Assert.Throws<ArgumentException>(() => UserAccount.RegisterCustomer(name, "01012345678", null, Now));
        Assert.Equal("fullName", ex.ParamName);
    }

    [Fact]
    public void RegisterCustomer_RejectsNameLongerThan100()
    {
        Assert.Throws<ArgumentException>(() =>
            UserAccount.RegisterCustomer(new string('a', 101), "01012345678", null, Now));
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("a@b")]
    [InlineData("a b@example.com")]
    public void RegisterCustomer_RejectsInvalidEmail(string email)
    {
        var ex = Assert.Throws<ArgumentException>(() => UserAccount.RegisterCustomer("Mona", "01012345678", email, Now));
        Assert.Equal("email", ex.ParamName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void RegisterCustomer_EmailIsOptional(string? email)
    {
        var account = UserAccount.RegisterCustomer("Mona", "01012345678", email, Now);
        Assert.Null(account.Email);
    }
}