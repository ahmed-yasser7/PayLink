namespace PayLink.Domain.Billers;

public class Promotion
{
    public Guid PromotionId { get; init; } = Guid.NewGuid();
    public Guid BillerId { get; init; }
    public DateTimeOffset StartsAt { get; init; }
    public DateTimeOffset EndsAt { get; init; }
    public bool Active { get; init; } = true;

    public bool IsActiveAt(DateTimeOffset time)
    {
        return Active && time >= StartsAt && time < EndsAt;
    }
}