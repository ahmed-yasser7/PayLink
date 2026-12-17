namespace PayLink.Application.Notifications;

public interface ICustomerContactPort
{
    Task<string?> GetPhoneAsync(long customerUserId, CancellationToken ct = default);
}