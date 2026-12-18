# Chain of Responsibility pattern: fraud checks

## Problem
Before any money is held, every payment must pass five fraud checks (section 2.7 of the brief, FR-16 to FR-19):

| # | Rule | Fails when | Reason |
|---|---|---|---|
| 1 | Account not blocked | the customer is blocked (by an admin or by rule 4) | `AccountBlocked` |
| 2 | Service active | the biller's service is switched off | `ServiceInactive` |
| 3 | Daily limit | today's paid total + this TOTAL (bill + fee) is above 5,000 EGP (basic) or 30,000 EGP (verified), Cairo day | `DailyLimitExceeded` |
| 4 | Velocity | more than 5 payments in 60 seconds; also blocks the account for 10 minutes | `VelocityExceeded` |
| 5 | Amount range | the BILL is below 5 EGP or above 10,000 EGP | `BelowMinimumAmount` / `AboveMaximumAmount` |

The first failing rule decides the rejection reason the customer sees (FR-18). All numbers come from
`PayLink:Limits` and `PayLink:Velocity` in configuration. New rules (for example a new-device check)
are likely, so adding one must not mean editing the others or the payment flow.

## Code before (the naive version)
```csharp
public async Task<string?> CheckFraudAsync(Payment p)
{
    if (await _accounts.IsBlockedAsync(p.CustomerId)) return "blocked";
    if (!await _services.IsActiveAsync(p.ServiceId)) return "inactive";
    var today = await _payments.SumTodayAsync(p.CustomerId);
    if (today + p.Total > (verified ? 30000 : 5000)) return "daily limit";
    if (await _payments.CountLastMinuteAsync(p.CustomerId) >= 5) { await _accounts.BlockAsync(p.CustomerId); return "velocity"; }
    if (p.Bill < 5 || p.Bill > 10000) return "amount";
    return null;
}
```
One method knows every rule and every data source, the limits are hard-coded, a rule cannot be
tested alone, and the order is hidden in the line order of one method.

## AI prompts and answers
- Prompt (16 Dec): "Implement the five fraud
  rules (account not blocked, service active, daily limit, velocity, amount range). Write the failing
  tests first, then the green commit."
- Answer: failing tests for every rule and for the chain first (red commit `28face4`), then an
  `IFraudRule` interface with `SetNext` and `CheckAsync`, a `FraudRuleBase` that runs the rule and passes
  to the next one only on success, one class per rule, and `FraudChainFactory` that links them in a fixed
  order and returns the first rule (green commit `224d821`). Registration in DI with temporary stand-ins
  for the ports followed in `d237f24`.

## My critique of the AI answer
- **Order is a decision, not an accident.** The order is fixed and tested (`FraudChainTests`):
  a blocked customer must hear "blocked", not "limit exceeded". Velocity comes after the daily limit,
  so a payment already refused for the limit does not also block the account. Section 5 of the report
  lists the rules in a different order; the code's order is the one that counts.
- **Daily limit on the TOTAL, amount range on the BILL.** The brief's wording allows both readings.
  The limit protects the wallet, so it counts what leaves the wallet (bill + fee); the 5 to 10,000
  range is about the bill itself. Both are covered by boundary tests.
- **Cairo day, not UTC day.** "Daily" starts at 00:00 Cairo time. When the machine has no time zone
  data (slim Docker image), the rule falls back to fixed UTC+2, which is one hour wrong in Egyptian
  summer time. Recorded as a known gap; the fix is installing `tzdata` in the runtime image.
- **Rules read data through ports.** The context carries only the request's facts. Each rule asks its
  own port (`IAccountBlockPort`, `IServiceStatusPort`, `IVerificationLevelPort`, `IPaymentHistoryPort`),
  so the rules do not depend on the database or on other modules. Until those modules existed, the
  ports had temporary stand-ins registered with `TryAdd`, so the real ones replace them with no change.
- **Built but not switched on.** The chain was registered by `AddFraudChain()`, but `Program.cs` did not
  call it until the PayBill endpoints were added (18 Dec). Until then the running app checked nothing.
  The API tests now run the real chain, so this cannot happen silently again.
- **A side effect in a check.** The velocity rule writes (it blocks the account). That is what FR-19
  asks, but it means the order really matters: the rule must only run for payments that passed 1 to 3.

## Final design
```text
PayBillService
   └─ IFraudRule.CheckAsync(context)                 (holds only the FIRST rule)
         └─ AccountNotBlockedRule  ──pass──>
            ServiceActiveRule      ──pass──>
            DailyLimitRule         ──pass──>
            VelocityRule           ──pass──>
            AmountRangeRule        ──pass──>  Passed
         any rule fails ──> stop, return FraudCheckResult.Reject(reason, detail)
```

| Chain role | Class |
|---|---|
| Handler interface | `IFraudRule` (`SetNext(next)`, `CheckAsync(FraudContext)`) |
| Shared chain mechanics | `FraudRuleBase` (runs `EvaluateAsync`, stops on failure, else calls the next rule) |
| Concrete handlers | `AccountNotBlockedRule`, `ServiceActiveRule`, `DailyLimitRule`, `VelocityRule`, `AmountRangeRule` |
| Builds the chain | `FraudChainFactory.Create(...)` (fixed order, returns the first rule) |
| Request | `FraudContext(CustomerUserId, ServiceId, BillAmount, TotalAmount, At)` |
| Result | `FraudCheckResult(Passed, Reason, Detail)`; PayBill maps `Reason` to a customer sentence |
| Registration | `AddFraudChain()` in `src/PayLink.Infrastructure/Fraud/` |

A new rule is one new class with one `EvaluateAsync` method, plus one `SetNext` line in the factory.
No other rule and no payment code changes. The time of the check (`At`) is passed in, so tests control
the velocity window and the Cairo day.

## Tests
- One test file per rule: `AccountNotBlockedRuleTests`, `ServiceActiveRuleTests`, `DailyLimitRuleTests`
  (basic and verified limits, exact limit, Cairo midnight), `VelocityRuleTests` (5th allowed, 6th blocked,
  the account is blocked for 10 minutes), `AmountRangeRuleTests` (4.99 / 5 / 10,000 / 10,000.01)
- `FraudChainTests`: a normal payment passes all five; each rule is reported before the next one;
  the chain stops at the first failure and later rules are not asked; after velocity trips, the next
  payment is stopped by the block
- `FraudRegistrationTests`: the chain works with the stand-ins, a real port registered later replaces
  the stand-in, and wired like `Program.cs` the notification handler is registered once
- PayBill tests: a failed check rejects the payment, nothing is held and the biller is not called

## Where it lives
| Pattern | Folders |
|---|---|
| Chain of Responsibility | `src/PayLink.Application/Fraud/`, `src/PayLink.Infrastructure/Fraud/`, `tests/PayLink.UnitTests/Fraud/` |