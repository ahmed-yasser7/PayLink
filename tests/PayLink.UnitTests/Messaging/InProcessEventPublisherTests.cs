using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using PayLink.Application.Events;
using PayLink.Domain.Common;
using PayLink.Domain.Payments;
using PayLink.Infrastructure.Messaging;

namespace PayLink.UnitTests.Messaging;

public class InProcessEventPublisherTests
{
    private static PaymentStateChanged AnEvent() =>
        new(EventId: Guid.NewGuid(),
            OccurredAt: DateTimeOffset.UtcNow,
            PaymentReference: "PAY-001",
            PaymentId: 42,
            CustomerUserId: 7,
            AgentUserId: null,
            ServiceId: 10,
            FromStatus: PaymentStatus.SentToBiller,
            ToStatus: PaymentStatus.Completed,
            BillAmount: Money.Egp(350m),
            Fee: Money.Egp(2.50m),
            Total: Money.Egp(352.50m),
            FailureReason: null);

    private static InProcessEventPublisher CreatePublisher(params IEventHandler<PaymentStateChanged>[] handlers)
    {
        var services = new ServiceCollection();

        foreach (var handler in handlers)
            services.AddSingleton(handler);

        return new InProcessEventPublisher(services.BuildServiceProvider(),
            NullLogger<InProcessEventPublisher>.Instance);
    }

    [Fact]
    public async Task Publish_CallsEveryRegisteredHandler()
    {
        var first = new CountingHandler();
        var second = new CountingHandler();

        await CreatePublisher(first, second).PublishAsync(AnEvent());

        Assert.Equal(1, first.Calls);
        Assert.Equal(1, second.Calls);
    }

    // Hard case #5: a crashing consumer must never block the payment.
    [Fact]
    public async Task Publish_WhenOneHandlerThrows_StillCallsTheOthersAndDoesNotThrow()
    {
        var healthy = new CountingHandler();
        var publisher = CreatePublisher(new ThrowingHandler(), healthy);

        var exception = await Record.ExceptionAsync(() => publisher.PublishAsync(AnEvent()));

        Assert.Null(exception);
        Assert.Equal(1, healthy.Calls);
    }

    [Fact]
    public async Task Publish_WithNoHandlers_DoesNothing()
    {
        var exception = await Record.ExceptionAsync(() => CreatePublisher().PublishAsync(AnEvent()));

        Assert.Null(exception);
    }

    private class CountingHandler : IEventHandler<PaymentStateChanged>
    {
        public int Calls { get; private set; }

        public Task HandleAsync(PaymentStateChanged domainEvent, CancellationToken ct = default)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }

    private class ThrowingHandler : IEventHandler<PaymentStateChanged>
    {
        public Task HandleAsync(PaymentStateChanged domainEvent, CancellationToken ct = default)
        {
            throw new InvalidOperationException("SMS service crashed");
        }
    }
}