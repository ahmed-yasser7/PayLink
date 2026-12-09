using PayLink.Domain.Billers;

namespace PayLink.UnitTests.Billers;

public class PromotionTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = new(2026, 12, 20, 0, 0, 0, TimeSpan.Zero);

    private static Promotion CreatePromotion() => new()
    {
        BillerId = Guid.NewGuid(),
        StartsAt = Start,
        EndsAt = End
    };

    [Fact]
    public void IsActiveAt_InsideThePeriod_IsTrue()
    {
        Assert.True(CreatePromotion().IsActiveAt(Start.AddDays(3)));
    }

    [Fact]
    public void IsActiveAt_ExactlyAtTheStart_IsTrue()
    {
        Assert.True(CreatePromotion().IsActiveAt(Start));
    }

    [Fact]
    public void IsActiveAt_ExactlyAtTheEnd_IsFalse()
    {
        Assert.False(CreatePromotion().IsActiveAt(End));
    }

    [Fact]
    public void IsActiveAt_BeforeTheStart_IsFalse()
    {
        Assert.False(CreatePromotion().IsActiveAt(Start.AddSeconds(-1)));
    }

    [Fact]
    public void IsActiveAt_WhenSwitchedOff_IsFalse()
    {
        var promotion = new Promotion
        {
            BillerId = Guid.NewGuid(),
            StartsAt = Start,
            EndsAt = End,
            Active = false
        };

        Assert.False(promotion.IsActiveAt(Start.AddDays(3)));
    }
}