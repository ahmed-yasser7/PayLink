using PayLink.Application.Notifications;

namespace PayLink.Infrastructure.Notifications;

// Fallback only: AddAccounts registers AccountCustomerContactPort (user_account.phone), which replaces this.
public class StandInCustomerContactPort : ICustomerContactPort
{
    public Task<string?> GetPhoneAsync(long customerUserId, CancellationToken ct = default)
    {
        return Task.FromResult<string?>("+20100000000");
    }
}