using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using PayLink.Application.Fraud;
using PayLink.Application.Notifications;
using PayLink.Domain.Accounts;
using PayLink.Domain.Wallets;
using PayLink.Infrastructure.Persistence;

namespace PayLink.Infrastructure.Accounts;

/// <summary>Reads the level from customer_profile. A user with no profile is treated as Basic (the stricter limit).</summary>
public sealed class AccountVerificationLevelPort(PayLinkDbContext db) : IVerificationLevelPort
{
    public async Task<VerificationLevel> GetVerificationLevelAsync(long customerUserId, CancellationToken ct = default)
    {
        var level = await db.Set<CustomerProfile>()
            .Where(p => p.UserId == customerUserId)
            .Select(p => (VerificationLevel?)p.VerificationLevel)
            .SingleOrDefaultAsync(ct);

        return level ?? VerificationLevel.Basic;
    }
}

/// <summary>
/// Reads the phone from user_account. Null for an unknown user: the SMS is skipped and the push is still sent.
/// Singleton (the notification handler is one), so each lookup opens its own scope for the DbContext.
/// </summary>
public sealed class AccountCustomerContactPort(IServiceScopeFactory scopes) : ICustomerContactPort
{
    public async Task<string?> GetPhoneAsync(long customerUserId, CancellationToken ct = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PayLinkDbContext>();

        return await db.Set<UserAccount>()
            .Where(a => a.UserId == customerUserId)
            .Select(a => a.Phone)
            .SingleOrDefaultAsync(ct);
    }
}