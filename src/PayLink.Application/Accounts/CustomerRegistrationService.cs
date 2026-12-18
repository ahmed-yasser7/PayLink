using PayLink.Application.Wallets;
using PayLink.Domain.Accounts;
using PayLink.Domain.Wallets;

namespace PayLink.Application.Accounts;

public sealed record RegisterCustomerCommand(string FullName, string Phone, string? Email);

public enum RegistrationStatus
{
    Registered,
    Invalid,
    PhoneTaken
}

/// <param name="Error">Set when Invalid or PhoneTaken.</param>
public sealed record RegistrationResult(
    RegistrationStatus Status,
    long? UserId = null,
    long? WalletId = null,
    VerificationLevel? VerificationLevel = null,
    string? Error = null);

public interface ICustomerRegistrationService
{
    Task<RegistrationResult> RegisterAsync(RegisterCustomerCommand command, CancellationToken ct = default);
}

/// <summary>
/// FR-1 / US-01: creates the account, its Basic customer profile and the customer's wallet.
/// Accounts and Wallet are one module sharing one unit of work (ADR-003), so one save writes all three
/// or none of them.
/// </summary>
public sealed class CustomerRegistrationService(
    IAccountRepository accounts,
    IWalletRepository wallets,
    TimeProvider clock) : ICustomerRegistrationService
{
    private const string PhoneTakenMessage = "This phone number is already registered.";

    public async Task<RegistrationResult> RegisterAsync(RegisterCustomerCommand command, CancellationToken ct = default)
    {
        UserAccount account;
        try
        {
            account = UserAccount.RegisterCustomer(command.FullName, command.Phone, command.Email, clock.GetUtcNow());
        }
        catch (ArgumentException ex)
        {
            return new RegistrationResult(RegistrationStatus.Invalid, Error: StripParamName(ex));
        }

        if (await accounts.PhoneExistsAsync(account.Phone, ct))
            return new RegistrationResult(RegistrationStatus.PhoneTaken, Error: PhoneTakenMessage);

        await accounts.AddAsync(account, ct);

        var wallet = new Wallet { OwnerAccountId = account.UserId, OwnerType = WalletOwnerType.Customer };
        await wallets.AddAsync(wallet);

        try
        {
            await accounts.SaveChangesAsync(ct);
        }
        catch (DuplicatePhoneException)
        {
            // Two registrations with the same phone at the same moment: the unique index lets one through.
            return new RegistrationResult(RegistrationStatus.PhoneTaken, Error: PhoneTakenMessage);
        }

        return new RegistrationResult(
            RegistrationStatus.Registered,
            account.UserId,
            wallet.WalletId,
            account.CustomerProfile!.VerificationLevel);
    }

    private static string StripParamName(ArgumentException ex) =>
        ex.ParamName is null ? ex.Message : ex.Message.Replace($" (Parameter '{ex.ParamName}')", "");
}