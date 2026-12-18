# PayLink: Final Report (Phase 2)

> Maximum 15 pages. Each section shows its page budget and its owner.
> Owners: **A** = DevOps, **Hesham** = Design and Architecture, **Yassin** = Analysis (report editor).
> Replace every line in [square brackets] with real content; delete these notes before exporting to PDF.

## 1. Introduction and team roles (0.5 page, Yassin)
- What PayLink is, in 3 to 4 sentences.
- Roles in Phase 2 (they rotate between phases, and the brief asks us to name who led what):
  - Requirements and product lead: [name]
  - Quality and DevOps lead: [name]
  - Architecture lead: [name]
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

Tests: [number] unit tests and [number] SQL Server integration tests for these modules; TDD evidence in the history of wallet hold, fee strategies and notification retry.

### 4.2 Payment Processing, Fraud checks (Hesham)
[state machine, PayBill flow, fraud chain]
### 4.3 Biller Integration, mock billers, Reconciliation (A)
[adapters, timeouts and retries, callbacks, settlement]

## 5. Design pattern catalogue (2 pages, all; Yassin assembles)
| Pattern | Problem it solves | Where | Note |
|---|---|---|---|
| Strategy | Fee rules per service type | `Domain/Fees` | `docs/patterns/strategy.md` |
| Observer | Payment events to notifications without coupling | `Application/Notifications`, `Infrastructure/Messaging` | `docs/patterns/observer.md` |
| State | Payment life cycle | [folder] | [note] |
| Chain of Responsibility | Fraud checks | [folder] | [note] |
| Adapter + Factory | One adapter per biller | [folder] | [note] |
| [Command, if used] | [retries] | [folder] | [note] |

One short paragraph per pattern: why it fits, and the most important critique of the AI's version.

## 6. Hard cases and testing (2 pages, A collects, each owner fills their rows)
| # | Hard case | Automated test | Result |
|---|---|---|---|
| 1 | Same payment sent twice | [test name] | [pass] |
| 2 | ElectroCo takes 12 s | [test name] | [pass] |
| 3 | AquaCo refuses | [test name] | [pass] |
| 4 | Two payments at once, balance covers one | `WalletConcurrencyIntegrationTests.TwoHoldsAtTheSameMoment_OneSucceedsAndTheOtherGetsInsufficientFunds` | pass (SQL Server) |
| 5 | SMS provider down | `PaymentNotificationHandlerTests.WhenTheSmsProviderIsDown_SmsEndsUndeliveredAndPushStillArrives`, `InProcessEventPublisherTests.Publish_WhenOneHandlerThrows_StillCallsTheOthersAndDoesNotThrow` | pass |
| 6 | TopUpNet callback twice | [test name] | [pass] |
| 7 | Settlement file lists a Failed payment | [test name] | [pass] |
| 8 | New biller | [test name] | [pass] |

- Test totals and **coverage on domain logic** (from the CI coverage gate): [numbers]
- **TDD evidence:** at least 3 features where the commit history shows test, then code, then cleanup:
  [feature, commit hashes] (Yassin: wallet hold, fee strategies, notification retry)

## 7. Change request: ElectroCo API v2 (1 page, A)
- What changed in the API (field names, piasters, signing).
- The exact files changed, and proof that no other module changed.

## 8. Pipeline and deployment (1.5 pages, A)
- CI stages: build, lint, tests with SQL Server, coverage gate, images, local deploy, health check.
- Rollback step.
- Deployment comparison: local vs two cloud options (cost, scaling, risk), summary of the one-page document.

## 9. Lessons about AI (1.5 pages, Yassin, with input from all)
- Numbers from `docs/prompt-log.md`: [total entries], [accepted], [fixed], [rejected].
- Where AI helped most: [examples].
- Where it failed and how we caught it: wrong assumptions about our contracts, missing app wiring,
  wrong tool commands, invented events. Caught by compiler errors, CI, code review and reading the
  ER diagram.
- What we would do differently.

## 10. Known gaps and future work (0.5 page, Yassin)
- [from `docs/requirements.md` Known gaps, plus each teammate's]
