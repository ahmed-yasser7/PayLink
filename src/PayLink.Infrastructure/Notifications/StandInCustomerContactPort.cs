using PayLink.Application.Notifications;

namespace PayLink.Infrastructure.Notifications;

// Temporary: returns a fixed test number until Accounts provides the real lookup.
public class StandInCustomerContactPort : ICustomerContactPort
{
    public Task<string?> GetPhoneAsync(long customerUserId, CancellationToken ct = default)
    {
        return Task.FromResult<string?>("+20100000000");
    }
}