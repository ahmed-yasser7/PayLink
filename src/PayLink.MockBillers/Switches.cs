using System.Collections.Concurrent;

namespace PayLink.MockBillers;

public enum BillerMode
{
    /// <summary>Answers normally.</summary>
    Normal,

    /// <summary>Refuses every payment with a business error code.</summary>
    Refuse,

    /// <summary>Records the payment, then answers only after TimeoutDelayMs (biller paid, PayLink gave up).</summary>
    Timeout,

    /// <summary>Does NOT record the payment and answers only after TimeoutDelayMs (biller never got it).</summary>
    TimeoutNoRecord,

    /// <summary>Every call returns HTTP 503 (outage).</summary>
    Down
}

/// <summary>Failure switches of one biller. Immutable: the admin API replaces it as a whole.</summary>
public sealed record BillerSwitch(
    BillerMode Mode = BillerMode.Normal,
    int DelayMs = 0,
    int TimeoutDelayMs = 15000,
    string CallbackOutcome = "success",   // TopUpNet only: success | failed | never
    bool DuplicateCallback = false,       // TopUpNet only: send the callback twice
    int CallbackDelayMs = 2000);          // TopUpNet only

public sealed record SwitchUpdate(
    BillerMode? Mode,
    int? DelayMs,
    int? TimeoutDelayMs,
    string? CallbackOutcome,
    bool? DuplicateCallback,
    int? CallbackDelayMs);

public sealed class SwitchBoard(IConfiguration config)
{
    public static readonly string[] Billers = ["electroco", "aquaco", "topupnet"];

    private readonly ConcurrentDictionary<string, BillerSwitch> _switches = new();

    private BillerSwitch Default() =>
        new(CallbackDelayMs: config.GetValue("TopUpNet:CallbackDelayMs", 2000));

    public BillerSwitch Get(string biller) => _switches.GetValueOrDefault(biller) ?? Default();

    public BillerSwitch Update(string biller, SwitchUpdate u)
    {
        return _switches.AddOrUpdate(
            biller,
            _ => Merge(Default(), u),
            (_, current) => Merge(current, u));
    }

    public void Reset() => _switches.Clear();

    public IReadOnlyDictionary<string, BillerSwitch> All() =>
        Billers.ToDictionary(b => b, Get);

    /// <summary>Natural latency of the biller (configuration) plus the DelayMs switch.</summary>
    public Task LatencyAsync(string biller, CancellationToken ct)
    {
        var ms = config.GetValue($"Latency:{biller}", 0) + Get(biller).DelayMs;
        return ms > 0 ? Task.Delay(ms, ct) : Task.CompletedTask;
    }

    private static BillerSwitch Merge(BillerSwitch s, SwitchUpdate u) => s with
    {
        Mode = u.Mode ?? s.Mode,
        DelayMs = u.DelayMs ?? s.DelayMs,
        TimeoutDelayMs = u.TimeoutDelayMs ?? s.TimeoutDelayMs,
        CallbackOutcome = u.CallbackOutcome ?? s.CallbackOutcome,
        DuplicateCallback = u.DuplicateCallback ?? s.DuplicateCallback,
        CallbackDelayMs = u.CallbackDelayMs ?? s.CallbackDelayMs
    };
}