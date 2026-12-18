# PayLink: Final Report (Phase 2)

> Maximum 15 pages. Each section shows its page budget and its owner.
> Owners: **A** = DevOps, **Hesham** = Design and Architecture, **Yassin** = Analysis (report editor).
> Replace every line in [square brackets] with real content; delete these notes before exporting to PDF.

## 1. Introduction and team roles (0.5 page, Yassin)
- What PayLink is, in 3 to 4 sentences.
- Roles in Phase 2 (they rotate between phases, and the brief asks us to name who led what):
  - Requirements and product lead: Yassin Wael
  - Quality and DevOps lead: Ahmed Yasser
  - Architecture lead: Hesham Sherif
- Repository link and the `final` tag.

## 2. Architecture overview (2 pages, Hesham)
- Layered / hexagonal modular monolith: Domain, Application, Infrastructure, API. [one diagram]
- The modules and who owns which data (ADR-003).
- How modules communicate (ADR-002): direct interfaces inside the monolith, events for Notifications
  and Reconciliation, and how that evolves to a message broker.
- Short summary of ADR-001 to ADR-003 (options compared, choice, trade-off).

## 3. Quality analysis (1 page, Hesham)
- Performance: [measured or estimated payments per second; hot rows such as the SYSTEM wallet]
- Availability: a biller outage does not stop payments to other billers; a failed notification never
  blocks a payment.
- Modifiability: adding a biller touches only Biller Integration and configuration (hard case #8).

## 4. Modules (3 pages, each owner about 1 page)
4.1 Accounts and Wallet, Fees, Notifications (Yassin)

Wallet and ledger. A wallet has two balances, available and held, and every change to them writes a ledger row in the same step. Following the ER diagram, one row is one movement on one bucket: a hold debits available and credits held, a release does the opposite, a capture debits held, and credits (top-up, refund, fee income, agent commission) credit available. Each row stores its balance_after, and a test proves that the stored balances always equal the ledger sum (FR-5).

WalletService implements the team contract IWalletService (ADR-002/003). Business outcomes are returned as statuses, never thrown: Succeeded, AlreadyApplied, InsufficientFunds, WalletNotFound, HoldNotFound, InvalidAmount. Every operation is idempotent by payment reference: a repeated hold, capture, release or credit returns AlreadyApplied and moves no money (hard case #1).

Atomic settle. When a biller confirms, one call captures the customer's hold, credits the full fee to a SYSTEM wallet, and pays the agent commission (40% of the fee) out of the SYSTEM wallet. All checks run before any change, and everything is saved in one transaction, so a failure leaves every wallet untouched. The SYSTEM wallet is seeded by the AddWallets migration.

Persistence and concurrency (hard case #4). Wallets and ledger rows are stored with EF Core, following the same pattern as payments: Money as decimal(18,2), enums as text, and a row_version column. When two requests change the same wallet at the same moment, the second save is refused; the service then reloads the wallet and checks again (up to 5 attempts). The integration test runs two holds of 352.50 EGP on a 500 EGP wallet at the same time against SQL Server: one succeeds, the other gets InsufficientFunds, and the balance never goes negative. A unique index on (wallet, entry type, bucket, reference) stops duplicate rows at database level.

Fees (Strategy pattern). Each fee rule is its own class behind IFeeCalculationStrategy: flat 2.50 EGP (electricity, water), 1.5% with a 1 EGP minimum (mobile top-up), tiered 2 / 4 EGP (internet), and zero during a promotion for its own biller. PricingStrategyFactory picks the rule; FeeCalculator is the public entry point for Payment Processing and also computes the agent commission. All numbers live in configuration.

Notifications (Observer pattern, hard case #5). Payment Processing publishes PaymentStateChanged after each saved state change. InProcessEventPublisher calls every handler in isolation and logs failures, so a crashing consumer never blocks a payment. PaymentNotificationHandler sends an SMS and a push message (receipt, "being processed", or a failure message with the reason), ignores repeated events, and retries a failed delivery 3 times before marking it Undelivered. With the SMS provider down, the SMS ends undelivered and the push still arrives.

Not finished (see section 10). Customer registration, verification level and account blocking (FR-1, FR-2, FR-21) were not built; the fraud ports and the customer phone lookup ship as stand-ins; the Biller Catalog has no database implementation; created_by and reason are not yet stored on ledger rows.

Tests: 76 unit tests and 4 SQL Server integration tests for these modules (wallet 38, fees 16, notifications 17, reconciliation 5; integration: wallet persistence and concurrency); TDD evidence in the history of wallet hold, fee strategies and notification retry.
### 4.2 Payment Processing, Fraud checks (Hesham)
[state machine, PayBill flow, fraud chain]
### 4.3 Biller Integration, mock billers, Reconciliation (A)
[adapters, timeouts and retries, callbacks, settlement]

## 5. Design pattern catalogue (2 pages, all; Yassin assembles)
| Pattern | Problem it solves | Where | Note |
|---|---|---|---|
| Strategy | One fee rule per service type (flat, percentage with minimum, tiered, promotion) without an if/else chain | `src/PayLink.Domain/Fees/`, `src/PayLink.Application/Fees/` | `docs/patterns/strategy.md` |
| Observer | Payment state changes reach notifications (and later audit, reconciliation) without the payment depending on them | `src/PayLink.Application/Notifications/`, `src/PayLink.Infrastructure/Messaging/` | `docs/patterns/observer.md` |
| State | Payment life cycle: only the transitions of section 2.5 are allowed | `src/PayLink.Domain/Payments/` | [Hesham: note] |
| Chain of Responsibility | Fraud checks as a chain of rules (blocked account, service active, amount range, daily limit, velocity) | `src/PayLink.Application/Fraud/` | [Hesham: note] |
| Adapter + Factory | One adapter per biller protocol (REST, SOAP-style XML, asynchronous callback) behind one interface | `src/PayLink.Application/Billers/`, `src/PayLink.Infrastructure/Billers/` | [A: note] |

Strategy. Each fee rule is a small class behind IFeeCalculationStrategy, and PricingStrategyFactory picks one from the service type and any active promotion. A new rule is a new class plus one line in the factory. The main critique of the AI's version: it first delivered every rule in one large block; rebuilding it rule by rule, test first, produced code we understand and boundary tests for decisions the brief leaves open (rounding, the 200 EGP tier, promotion dates).

Observer. Payment Processing publishes PaymentStateChanged; InProcessEventPublisher calls each IEventHandler in isolation, so a failing consumer never blocks a payment (hard case #5). The main critique: the AI's first publisher swallowed errors silently and its first events carried a phone number; the final version logs every handler failure and the event carries only a user id.

[Hesham: one paragraph each for State and Chain of Responsibility.] [A: one paragraph for Adapter + Factory.]
## 6. Hard cases and testing (2 pages, A collects, each owner fills their rows)
| # | Hard case | Automated test | Result |
|---|---|---|---|
| 1 | Same payment sent twice | [test name] | [pass] |
| 2 | ElectroCo takes 12 s | [test name] | [pass] |
| 3 | AquaCo refuses | [test name] | [pass] |
| 4 | Two payments at once, balance covers one | `WalletConcurrencyIntegrationTests.TwoHoldsAtTheSameMoment_OneSucceedsAndTheOtherGetsInsufficientFunds` | pass (SQL Server) |
| 5 | SMS provider down | `PaymentNotificationHandlerTests.WhenTheSmsProviderIsDown_SmsEndsUndeliveredAndPushStillArrives`, `InProcessEventPublisherTests.Publish_WhenOneHandlerThrows_StillCallsTheOthersAndDoesNotThrow` | pass |
| 6 | TopUpNet callback twice | [test name] | [pass] |
| 7 | Settlement file lists a Failed payment | `ReconcilerTests.Hard_case_7_failed_payment_that_the_biller_settled_is_flagged` | pass |
| 8 | New biller | [test name] | [pass] |

- Test totals and **coverage on domain logic** (from the CI coverage gate, minimum 70%): line coverage 95.5% (649 of 679 lines), branch coverage 91.5% (218 of 238 branches), measured on the Domain and Application assemblies. All tests pass in CI; final total: [number, filled after the last merge].
- **TDD evidence:** at least 3 features where the commit history shows test, then code, then cleanup:
    Wallet hold: `7a0d3f9` → `d4ce637`, safety rules `a7e671c` → `157053c`; fee strategies: flat `b63ac61` → `6f0d150`, percentage-min `8d27e2b` → `812732f`, tiered internet `7733971` → `7aa3b34`; notification retry: `8cb2d25` → `42a7de5`; hard case #4: `e5325b1` → `6f866cb` (each pair is the failing test commit, then the commit that makes it pass).

## 7. Change request: ElectroCo API v2 (1 page, A)
- What changed in the API (field names, piasters, signing).
- The exact files changed, and proof that no other module changed.

## 8. Pipeline and deployment (1.5 pages, A)
- CI stages: build, lint, tests with SQL Server, coverage gate, images, local deploy, health check.
- Rollback step.
- Deployment comparison: local vs two cloud options (cost, scaling, risk), summary of the one-page document.

## 9. Lessons about AI
 
**Numbers from the prompt log** (`docs/prompt-log.md`): 42 entries in total.
 
| Verdict | Entries | Share |
|---|---|---|
| Accepted as given | 15 | 36% |
| Fixed before use | 25 | 60% |
| Rejected | 2 | 5% |
 
So in almost two out of three cases, the first AI answer needed a correction before we could use it.
 
**Where AI helped most**
- Turning a requirement into a sequence of small, test-first steps (failing test, code, cleanup),
  which is also where most of our TDD evidence comes from.
- Proposing test cases, especially boundaries: exactly 200 EGP, the exact start and end of a
  promotion, the fourth notification attempt, two payments at the same moment.
- Following an existing pattern once it was shown: the wallet's EF Core mapping copied the payment
  persistence conventions (`Money` converter, `row_version`, repository error handling).
- Explaining concepts while coding: interfaces versus base classes, namespaces, optimistic
  concurrency, Git branching and rebasing.
 
**Where AI failed, and how we caught it**
- **Wrong assumptions about our own design.** It used Guid ids, raw decimals and its own event
  types, while the ER diagram, the `Money` type and the team contract said otherwise. Caught by
  reading the ER diagram and the contract files, and by teammate review.
- **Things left out.** It built the event publisher but never switched it on in `Program.cs`. Caught
  by a grep before the code freeze.
- **Small but breaking mistakes.** A Git command that skipped new files, a migration command with
  the wrong startup project, a duplicated method after an edit, a unique index that would have
  rejected our own data. Caught by the compiler, by CI (the lint step failed twice on formatting), and
  by a teammate's review.
- **Too much at once.** Large blocks of finished code were hard to review and to explain; asking for
  one explained step at a time worked much better.
 
**What we would do differently**
- Give the AI the team's contracts, ER diagram and existing code **before** asking for a design.
- Run the same checks as CI (`dotnet format`, release build, tests) before every push.
- Log each AI suggestion as it happens, including the rejected ones; the log is what made these
  numbers possible.
 
[Teammates: add one example each of your own, if you have a better one.]
 

## 10. Known gaps and future work
 
- **Accounts:** customer registration, verification levels and account blocking (FR-1, FR-2, FR-21)
  were not built. Wallets can be opened through the API, but there is no user account table yet.
- **Fraud ports:** account block, verification level and service status run on stand-ins, so the
  fraud rules always see an unblocked, basic customer and an active service.
- **Customer phone lookup:** a stand-in returns a fixed test number until Accounts provides the real
  lookup from `user_account.phone`.
- **Biller Catalog:** `IBillerCatalog` exists without a database implementation; admin editing of
  billers, fees and limits (FR-6, FR-24) is not available.
- **Ledger audit fields:** `created_by` and `reason` are not yet stored on ledger rows.
- **Notifications:** processed event ids and retry state live in memory (lost on restart); retries
  are immediate, without a delay; the push recipient is a placeholder.
- **Performance:** the SYSTEM wallet is updated by every settlement and will be a hot row under load;
  conflicts are retried, but this was not measured against the 100 payments per second target.
- [Hesham: payment and fraud gaps]
- [A: biller, reconciliation and deployment gaps]
 