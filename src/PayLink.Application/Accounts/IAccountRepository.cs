using PayLink.Domain.Accounts;

namespace PayLink.Application.Accounts;

public interface IAccountRepository
{
    Task<UserAccount?> GetAsync(long userId, CancellationToken ct = default);
    Task<bool> PhoneExistsAsync(string phone, CancellationToken ct = default);

    /// <summary>Tracks a new account. Its UserId is assigned here, before saving.</summary>
    Task AddAsync(UserAccount account, CancellationToken ct = default);

    /// <summary>Throws <see cref="DuplicatePhoneException"/> when the phone is already registered.</summary>
    Task SaveChangesAsync(CancellationToken ct = default);
}

public sealed class DuplicatePhoneException(string message, Exception? inner = null) : Exception(message, inner);