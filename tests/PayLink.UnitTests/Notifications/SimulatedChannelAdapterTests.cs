using Microsoft.Extensions.Logging.Abstractions;

using PayLink.Domain.Notifications;
using PayLink.Infrastructure.Notifications;

namespace PayLink.UnitTests.Notifications;

public class SimulatedChannelAdapterTests
{
    private static Notification CreateNotification() => new()
    {
        PaymentId = Guid.NewGuid(),
        Channel = NotificationChannel.Sms,
        Recipient = "+20100000000",
        Message = "Your payment was completed"
    };

    [Fact]
    public void Send_ByDefault_Succeeds()
    {
        var adapter = new SmsAdapter(NullLogger<SmsAdapter>.Instance, new SimulatedChannelOptions());

        var result = adapter.Send(CreateNotification());

        Assert.True(result.Success);
    }

    [Fact]
    public void Send_WhenSimulatingAFailure_FailsWithAnError()
    {
        var options = new SimulatedChannelOptions { SimulateFailure = true };
        var adapter = new SmsAdapter(NullLogger<SmsAdapter>.Instance, options);

        var result = adapter.Send(CreateNotification());

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }
}