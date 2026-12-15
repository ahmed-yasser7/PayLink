using PayLink.Domain.Payments;

using Xunit;

namespace PayLink.Domain.Tests;

// Group 5: the State pattern needs one state class per PaymentStatus value. These tests protect the decision to
// have 8 state classes (the Phase 1 class diagram had 6): add a status without a class, or add a duplicate
// class, and a test fails. The classes are found by reflection, so a new state is checked automatically.
public class PaymentStateMappingTests
{
    private static List<IPaymentState> AllStateClasses() =>
        typeof(IPaymentState).Assembly.GetTypes()
            .Where(t => typeof(IPaymentState).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false })
            .Select(t => (IPaymentState)Activator.CreateInstance(t)!)
            .ToList();

    public static IEnumerable<object[]> AllStatuses() =>
        Enum.GetValues<PaymentStatus>().Select(status => new object[] { status });

    [Theory]
    [MemberData(nameof(AllStatuses))]
    public void EveryPaymentStatus_HasExactlyOneStateClass(PaymentStatus status)
    {
        var matches = AllStateClasses().Where(state => state.Status == status).ToList();

        Assert.Single(matches);
    }

    [Fact]
    public void ThereAreNoStateClassesWithoutAPaymentStatus()
    {
        Assert.Equal(Enum.GetValues<PaymentStatus>().Length, AllStateClasses().Count);
    }
}