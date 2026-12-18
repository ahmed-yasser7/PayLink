# Strategy pattern: fee calculation

## Problem
The service fee depends on the kind of bill (section 2.6 of the brief):

| Service | Fee rule |
|---|---|
| Electricity, water | fixed 2.50 EGP |
| Mobile top-up | 1.5% of the amount, minimum 1 EGP |
| Internet | 2 EGP up to 200 EGP, 4 EGP above |
| Promotion | 0 for one chosen biller between two dates |

New billers and new fee rules will keep coming, and every number must live in configuration,
not in code.

## Code before (the naive version)
```csharp
public decimal CalculateFee(string serviceType, decimal amount, bool promotionActive)
{
    if (promotionActive) return 0m;
    if (serviceType == "Electricity" || serviceType == "Water") return 2.50m;
    if (serviceType == "MobileTopUp") return Math.Max(Math.Round(amount * 0.015m, 2), 1m);
    if (serviceType == "Internet") return amount <= 200m ? 2m : 4m;
    throw new ArgumentException("Unknown service");
}
```
Every new rule edits this one method, the numbers are hard-coded, no rule can be tested on its own,
and the promotion check is mixed into the fee logic.

## AI prompts and answers
- Prompt: "could u use the names (methods) from this class diagram uml so we dint need to refine a lot".
  Answer: the whole fee module at once (interface, four strategies, factory) in one large block.
- Follow-up prompt: "i want you to explain everything, dont just write bunch of nonsense code, i want
  to type in the code". The module was then rebuilt one rule at a time, test first:
  `FlatFeeStrategy`, `PercentageMinFeeStrategy`, `TieredInternetFeeStrategy`,
  `PromotionalZeroFeeStrategy`, then `Promotion`, `PricingStrategyFactory` and `FeeCalculator`.

## My critique of the AI answer
- **Too much at once.** The first answer was a single block covering every rule, which I could not
  review or explain. Rebuilding it one tested rule at a time gave TDD evidence and code I understand.
- **Decisions the brief does not make.** The AI chose rounding to 2 decimals with halves rounded up,
  a promotion period with the start included and the end excluded, and exactly 200 EGP as the low
  internet tier. I kept them, added boundary tests for each (200 vs 200.01, the exact start and end
  instants), and listed them in the decisions table.
- **Wrong id type.** `BillService` and `Promotion` first used `Guid` ids. The ER diagram and the
  `PaymentStateChanged` event use `long`, so they were changed.
- **Mixed money types.** The strategies return `decimal`, while the rest of the system uses the team's
  `Money` type. `FeeCalculator` wraps the result in `Money`. Moving the strategies themselves to
  `Money` is a known gap.
- **Interface or base class?** I asked whether `CalculateFee` should be written once in a base class
  and overridden. The rules share no code, so an interface fits better; an abstract base class
  (Template Method) would only pay off if every rule shared a step such as rounding.
- **One small compromise:** a new service type still needs one new line in the factory's `switch`.
  Every existing strategy stays untouched.

## Final design
```text
Payment Processing
   └─ IFeeCalculator.CalculateFeeAsync(serviceId, billAmount, at)
         └─ FeeCalculator                         (context)
               ├─ IBillerCatalog                  (finds the service and any promotion)
               └─ PricingStrategyFactory          (picks the strategy)
                     ├─ FlatFeeStrategy
                     ├─ PercentageMinFeeStrategy
                     ├─ TieredInternetFeeStrategy
                     └─ PromotionalZeroFeeStrategy
```

| Strategy role | Class |
|---|---|
| Strategy interface | `IFeeCalculationStrategy` (`CalculateFee(PricingContext)`) |
| Concrete strategies | `FlatFeeStrategy`, `PercentageMinFeeStrategy`, `TieredInternetFeeStrategy`, `PromotionalZeroFeeStrategy` |
| Chooses the strategy | `PricingStrategyFactory.ResolveStrategy(service, promotion, at)` |
| Context used by other modules | `FeeCalculator` (implements `IFeeCalculator`) |
| Configuration | `FeeOptions` (fee numbers and the 40% agent commission rate) |

The promotion strategy applies only when the promotion belongs to the service's own biller and is
active at the given time. The time is passed in, never read from the clock, so the rules are
testable and a fee is never recalculated if a promotion ends between creation and settlement.

## Tests
- `FeeStrategyTests`: each rule, including the minimum top-up fee, rounding, and the 200 / 200.01
  internet boundary
- `PromotionTests`: inside the period, exactly at the start, exactly at the end, before the start,
  switched off
- Pricing strategy factory tests: the right strategy per service type; the promotion applies only to
  its own biller and only inside its dates
- `FeeCalculatorTests`: flat fee through the real factory, zero fee during a promotion, unknown
  service, agent commission 40% of the fee and 0 on a zero fee

## Where it lives
| Pattern | Folders |
|---|---|
| Strategy | `src/PayLink.Domain/Fees/`, `src/PayLink.Application/Fees/`, `tests/PayLink.UnitTests/Fees/`, `tests/PayLink.UnitTests/Billers/PromotionTests.cs` |