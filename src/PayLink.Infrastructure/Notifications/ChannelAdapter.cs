using Microsoft.Extensions.Logging;

namespace PayLink.Infrastructure.Notifications;

public class SmsAdapter : SimulatedChannelAdapter
{
    public SmsAdapter(ILogger<SmsAdapter> logger, SimulatedChannelOptions options)
        : base(logger, options) { }

    protected override string ChannelName => "SMS";
}

public class PushAdapter : SimulatedChannelAdapter
{
    public PushAdapter(ILogger<PushAdapter> logger, SimulatedChannelOptions options)
        : base(logger, options) { }

    protected override string ChannelName => "Push";
}

public class EmailAdapter : SimulatedChannelAdapter
{
    public EmailAdapter(ILogger<EmailAdapter> logger, SimulatedChannelOptions options)
        : base(logger, options) { }

    protected override string ChannelName => "Email";
}