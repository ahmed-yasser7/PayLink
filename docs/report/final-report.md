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
PayLink is a **hexagonal modular monolith**: one deployable ASP.NET Core application, split into modules,
with the business rules in the centre and every outside system (database, billers, SMS, push) behind a
port (an interface) with a replaceable adapter.

```text
            HTTP (controllers, callbacks)                       PayLink.API
                         │
   ┌─────────────────────▼──────────────────────────────┐
   │  Application: use cases and ports                  │      PayLink.Application
   │  PayBillService, BillInquiryService, fraud chain,  │
   │  FeeCalculator, WalletService contract, events     │
   │   ports: IPaymentRepository, IWalletService,       │
   │          IBillerAdapter, IFraudRule, IEventPublisher│
   └───────┬──────────────────────────────▲─────────────┘
           │ uses                         │ implements
   ┌───────▼────────────┐      ┌──────────┴──────────────────────┐
   │ Domain             │      │ Infrastructure                   │  PayLink.Infrastructure
   │ Payment + 8 states │      │ EF Core / SQL Server repositories│
   │ Wallet, Money, fees│      │ ElectroCo, AquaCo, TopUpNet      │
   │ (no dependencies)  │      │ adapters, SMS/push, publisher    │
   └────────────────────┘      └──────────────────────────────────┘
```

Dependencies point inwards only: Domain depends on nothing, Application on Domain, and Infrastructure
and API on Application. A test checks the layering (`NewBillerTests`).

**Modules and data (ADR-003).** One SQL Server database, but every table has exactly one owning module
that writes it; others call that module's interface. Payment Processing owns `payment` and
`payment_status_history` and never touches wallet tables: it calls `IWalletService` to hold, settle and
release money. Accounts and Wallet owns `wallet` and `ledger_entry`; Fees owns the fee rules; Biller
Integration owns callbacks. One database keeps hold, capture, fee and commission in one transaction.

**Communication (ADR-002).** The money path is synchronous: PayBill calls the fraud chain, the fee
calculator, the wallet and the biller adapter through interfaces, in order, and gets an answer from each.
Announcements are events: after a payment's state change is saved, a `PaymentStateChanged` event goes to
Notifications (and later Audit and Reconciliation) through `IEventPublisher`. Only Payment Processing changes
a payment's state; Reconciliation and biller callbacks ask it to, through `IPaymentResolver`. Today the
publisher is in-process; moving Notifications and Reconciliation to a message broker replaces only the
publisher's adapter, not the code that publishes.

**Decisions (ADR-001 to ADR-003).**

| ADR | Options compared | Choice | Trade-off accepted |
|---|---|---|---|
| 001 Architecture style | layered monolith, hexagonal modular monolith | hexagonal modular monolith, broker only for Notifications and Reconciliation | more interfaces and mapping code; the system scales as one unit |
| 002 Communication | direct calls, interfaces + events, everything over a broker | synchronous interfaces for money, events after commit for announcements | events are eventually consistent |
| 003 Data ownership | shared tables, one database with owned tables, database per service | one database, each table written by one module | one database is a shared point of failure and a scaling limit |

The choice paid off in Phase 2: ElectroCo API v2 (section 7) and a new test biller (hard case 8) changed
only Biller Integration and configuration, and every module was built and tested against fakes of the
others before the real implementations existed.

## 3. Quality analysis (1 page, Hesham)
**Performance.** Target: 100 payments per second. *Not measured*; this is an estimate. A payment makes
about 6 small database writes (create, three state saves, hold, settle) and one biller call. The biller
call dominates: up to the 10-second timeout, but the request thread is not blocked while waiting (all I/O
is `async`), so slow billers cost waiting time, not CPU. The risks are contention points, not average speed:
(1) the **SYSTEM wallet** is updated by every settlement, so it is a hot row; conflicts are detected with a
row version and retried, which keeps it correct but serialises settlements; (2) one customer's wallet is
also serialised, which is intended (hard case 4). Tactics if the target is missed: shard the SYSTEM
wallet into several income wallets, or post fee income asynchronously from the ledger.

**Availability.** A biller outage stays inside that biller: each adapter has its own timeout
(`LiveBillerTimeoutSeconds` = 10), and a timeout or 5xx becomes `TimedOut`, never an exception. The
payment then waits in `Unknown` with the money held, instead of failing or refunding blindly (hard case 2);
payments to other billers are unaffected. A failed notification never blocks a payment: handlers are
called after the state is saved, each in isolation, with 3 delivery attempts (hard case 5). Duplicate
requests and duplicate callbacks are absorbed by the idempotency key and by `AlreadyFinal` (hard cases 1
and 6). Weak spot: one application instance and one database; the deployment has a health check and
rollback (section 8) but no second instance.

**Modifiability.** Each likely change has one place to go:

| Change | Where it goes | Other code touched |
|---|---|---|
| new biller or biller API version | one adapter + one registration line + configuration | none (hard case 8, section 7) |
| new fee rule | one strategy class + one line in the factory | none |
| new fraud rule | one rule class + one `SetNext` line | none |
| new payment state | one state class + one line in `StateFor` | only the states that may move to it |
| change a limit, fee or timeout | `appsettings.json` | none (restart needed, see section 10) |

## 4. Modules (3 pages, each owner about 1 page)
4.1 Accounts and Wallet, Fees, Notifications (Yassin)

Wallet and ledger. A wallet has two balances, available and held, and every change to them writes a ledger row in the same step. Following the ER diagram, one row is one movement on one bucket: a hold debits available and credits held, a release does the opposite, a capture debits held, and credits (top-up, refund, fee income, agent commission) credit available. Each row stores its balance_after, and a test proves that the stored balances always equal the ledger sum (FR-5).

WalletService implements the team contract IWalletService (ADR-002/003). Business outcomes are returned as statuses, never thrown: Succeeded, AlreadyApplied, InsufficientFunds, WalletNotFound, HoldNotFound, InvalidAmount. Every operation is idempotent by payment reference: a repeated hold, capture, release or credit returns AlreadyApplied and moves no money (hard case #1).

Atomic settle. When a biller confirms, one call captures the customer's hold, credits the full fee to a SYSTEM wallet, and pays the agent commission (40% of the fee) out of the SYSTEM wallet. All checks run before any change, and everything is saved in one transaction, so a failure leaves every wallet untouched. The SYSTEM wallet is seeded by the AddWallets migration.

Persistence and concurrency (hard case #4). Wallets and ledger rows are stored with EF Core, following the same pattern as payments: Money as decimal(18,2), enums as text, and a row_version column. When two requests change the same wallet at the same moment, the second save is refused; the service then reloads the wallet and checks again (up to 5 attempts). The integration test runs two holds of 352.50 EGP on a 500 EGP wallet at the same time against SQL Server: one succeeds, the other gets InsufficientFunds, and the balance never goes negative. A unique index on (wallet, entry type, bucket, reference) stops duplicate rows at database level.

Fees (Strategy pattern). Each fee rule is its own class behind IFeeCalculationStrategy: flat 2.50 EGP (electricity, water), 1.5% with a 1 EGP minimum (mobile top-up), tiered 2 / 4 EGP (internet), and zero during a promotion for its own biller. PricingStrategyFactory picks the rule; FeeCalculator is the public entry point for Payment Processing and also computes the agent commission. All numbers live in configuration.

Notifications (Observer pattern, hard case #5). Payment Processing publishes PaymentStateChanged after each saved state change. InProcessEventPublisher calls every handler in isolation and logs failures, so a crashing consumer never blocks a payment. PaymentNotificationHandler sends an SMS and a push message (receipt, "being processed", or a failure message with the reason), ignores repeated events, and retries a failed delivery 3 times before marking it Undelivered. With the SMS provider down, the SMS ends undelivered and the push still arrives.

Not finished (see section 10). Customer registration (FR-1) was added at the end (section 4.3), but upgrading verification and account blocking (FR-2, FR-21) were not built; the account block and service status fraud ports ship as stand-ins; the Biller Catalog has no database implementation; created_by and reason are not yet stored on ledger rows.

Tests: 76 unit tests and 4 SQL Server integration tests for these modules (wallet 38, fees 16, notifications 17, reconciliation 5; integration: wallet persistence and concurrency); TDD evidence in the history of wallet hold, fee strategies and notification retry.
### 4.2 Payment Processing, Fraud checks (Hesham)

**State machine (State pattern).** A payment has the 8 states of section 2.5 of the brief. Each state is a
class that allows only its own transitions; everything else is refused by the base class, so FR-11 holds by
construction. A refused event returns `InvalidTransition`, or `AlreadyFinal` on Completed, Rejected and
Refunded, which is how a duplicate callback is ignored safely. Every move adds a history row (from, to,
reason, time) that support can read (FR-20). Unknown can only become Completed or Failed, never Refunded,
because the biller may already have the money.

**PayBill flow.** `PayBillService.PayAsync` runs one payment:

1. **Idempotency:** the same customer and `Idempotency-Key` returns the first result and charges nothing
   (hard case 1). Two identical requests at the same moment are caught by a unique index; the loser
   reloads the winner's payment and returns it.
2. Find the biller for the service, calculate the fee (Strategy pattern, section 4.1), create the payment
   in **Initiated** and save it, so even refused attempts are on record.
3. Check the paying wallet belongs to the customer (or the agent paying for them), else **Rejected**.
4. Run the **fraud chain**; any failed rule means **Rejected** with a clear sentence (FR-18).
5. **Hold** bill plus fee on the wallet; insufficient funds means **Rejected** (hard case 4). Then
   **FundsHeld**, then **SentToBiller**, each saved before the next step.
6. Act on the biller's answer: *Paid*: settle the hold (fee to PayLink, 40% commission to an agent) and
   **Completed**. *Timed out*: **Unknown**, money stays held (hard case 2). *Refused*: **Failed**, release
   the hold, then **Refunded** only if the release succeeded (hard case 3). *Pending* (TopUpNet): stays
   **SentToBiller** until the callback.

The API (`/api/payments`) offers bill inquiry (amount, fee and total before paying, FR-8), pay (201 for a
new payment, 200 for a replay, 400 without an `Idempotency-Key`, 404 for an unknown service) and lookup by
reference with the full history.

**Fraud chain (Chain of Responsibility).** Five rules run in a fixed order, and the first failure decides
the reason: (1) account not blocked, (2) service active, (3) daily limit on the total (bill + fee):
5,000 EGP basic or 30,000 EGP verified per Cairo day, (4) velocity: more than 5 payments in 60 seconds
is refused and blocks the account for 10 minutes, (5) amount range on the bill: 5 to 10,000 EGP. All
numbers come from configuration. The order matters: the velocity rule writes a block, so it only runs for
payments that passed rules 1 to 3.

**Tests:** 78 unit test cases for the state machine, 42 for the fraud chain, 40 for PayBill and 6 for
bill inquiry, plus 8 HTTP tests that run the real configuration, fraud chain and fee calculator. TDD evidence:
state machine `b08a3fb`, `bb193e6`, `842e5c5`; fraud chain `28face4` → `224d821`; PayBill `b1e1817` →
`9d1b05e`, `db93322` → `ca3a4a5`, `93e3fd3` → `4829c6c`; endpoints `cd0be9f` → `9d7dd3b`.
### 4.3 Biller Integration, mock billers, Reconciliation (Ahmed)

**Adapters (Adapter pattern).** Payment Processing talks to every biller through one port,
`IBillerAdapter` (inquire, pay, query status), and gets the adapter for a biller code from
`IBillerAdapterFactory` (Factory pattern). Each biller has one adapter that hides its protocol:
`ElectroCoV1Adapter` (REST/JSON, pounds), `ElectroCoV2Adapter` (new field names, piasters, signed
requests, section 7), `AquaCoAdapter` (SOAP-style XML) and `TopUpNetAdapter` (asynchronous JSON). The
wire format of each biller (its DTOs) is private to its folder; the rest of the system sees only `Money`
in pounds and four outcomes: `Paid`, `Refused` (with a `BillerRefusalReason` and the raw code for logs),
`Pending` and `TimedOut`. XML is parsed with DTD processing off, so a hostile reply cannot load external
entities.

**Timeouts.** Every call runs under the 10 s limit from `PayLink:Billers:LiveBillerTimeoutSeconds`. An
adapter never throws for a business outcome: no answer in time, a network error after the request was
sent, a 5xx, a 408 or 429, or an unreadable reply all return `TimedOut`, and PayBill turns that into
**Unknown** with the money still held (hard case 2). Only a clear refusal from the biller returns
`Refused`. This is the main design decision of the module: a wrong `Refused` would refund money the biller
may already have, while a wrong `TimedOut` only delays the result until a status check or reconciliation.

**Retries.** Adapters do not retry a payment themselves; a second payment request could pay a bill twice.
Instead each adapter offers `QueryStatusAsync(reference)`, and the payment reference is sent to the biller
as its idempotency key. The scheduled checks after 1, 5 and 15 minutes (FR-13) were not built (section 10).

**Callbacks (TopUpNet, hard case 6).** TopUpNet answers `202 ACCEPTED`, so the payment stays
**SentToBiller**. The result arrives at `POST /api/callbacks/topupnet` with the reference, `success` or
`failed`, a transaction id and a reason. The endpoint validates the payload (400 otherwise) and calls
`IPaymentResolver`, which applies the outcome through the state machine. A second callback for the same
payment gets `AlreadyFinal`, returns 200 `ignored` and is logged, so it never completes or refunds a
payment twice; an unknown reference returns 404.

**Mock billers.** `PayLink.MockBillers` is one separate project and container serving all four APIs
(ElectroCo v1 and v2, AquaCo, TopUpNet), with seed bills and admin switches per biller: `Refuse`,
`Timeout` (paid but slow), `TimeoutNoRecord` (slow and never received), `Down` (503), extra delay, and for
TopUpNet the callback outcome, delay and a duplicate callback. The hard cases are reproduced by flipping a
switch, both in tests and in the running stack (`docs/mock-billers.md`).

**Settlement and reconciliation (hard case 7).** The mock produces a daily settlement CSV per biller
(`GET /admin/settlement/{biller}?date=`). `Reconciler.Compare` (written by Yassin, Domain layer) compares
settlement lines with our payments and reports four kinds of difference: missing at PayLink, missing at
the biller, amount mismatch, and settled but not Completed. It only reports; it never moves money.

**Tests:** 59 unit test methods for the adapters and the factory (ElectroCo v1 10, v2 9, AquaCo 18,
TopUpNet 16, factory 4, new biller 2), 7 callback integration tests, 15 mock biller tests and the hard
case 6 end-to-end test on SQL Server. TDD evidence: ElectroCo v1 `54bc57f` → `f2a4034`, factory
`16a6262` → `95b6976`, AquaCo `abb7e1e` → `030d5ad`, TopUpNet `a9f294e` → `4d74d19`, hard case 8
`a092f01` → `dca687d`, ElectroCo v2 `d5bd86a` → `f130cd4`.

**Customer registration (FR-1).** Added in the last step: `POST /api/customers` creates the
`user_account`, a Basic `customer_profile` and the customer's wallet in one save, with the phone
normalised to `+201XXXXXXXXX` and unique (409 on a duplicate). The fraud chain now reads the real
verification level and Notifications the real phone number, instead of the stand-ins
(`bf17972`; 25 unit and 5 SQL Server tests).
### 4.3 Biller Integration, mock billers, Reconciliation (A)
[adapters, timeouts and retries, callbacks, settlement]

## 5. Design pattern catalogue (2 pages, all; Yassin assembles)
| Pattern | Problem it solves | Where | Note |
|---|---|---|---|
| Strategy | One fee rule per service type (flat, percentage with minimum, tiered, promotion) without an if/else chain | `src/PayLink.Domain/Fees/`, `src/PayLink.Application/Fees/` | `docs/patterns/strategy.md` |
| Observer | Payment state changes reach notifications (and later audit, reconciliation) without the payment depending on them | `src/PayLink.Application/Notifications/`, `src/PayLink.Infrastructure/Messaging/` | `docs/patterns/observer.md` |
| State | Payment life cycle: only the transitions of section 2.5 are allowed | `src/PayLink.Domain/Payments/` | `docs/patterns/state.md` |
| Chain of Responsibility | Fraud checks as a chain of rules (blocked account, service active, daily limit, velocity, amount range) | `src/PayLink.Application/Fraud/` | `docs/patterns/chain-of-responsibility.md` |
| Adapter + Factory | One adapter per biller protocol (REST, SOAP-style XML, asynchronous callback) behind one interface | `src/PayLink.Application/Billers/`, `src/PayLink.Infrastructure/Billers/` | `docs/patterns/adapter.md`, `docs/patterns/factory.md` |
| Adapter + Factory | One adapter per biller protocol (REST, SOAP-style XML, asynchronous callback) behind one interface | `src/PayLink.Application/Billers/`, `src/PayLink.Infrastructure/Billers/` | [A: note] |

Strategy. Each fee rule is a small class behind IFeeCalculationStrategy, and PricingStrategyFactory picks one from the service type and any active promotion. A new rule is a new class plus one line in the factory. The main critique of the AI's version: it first delivered every rule in one large block; rebuilding it rule by rule, test first, produced code we understand and boundary tests for decisions the brief leaves open (rounding, the 200 EGP tier, promotion dates).

Observer. Payment Processing publishes PaymentStateChanged; InProcessEventPublisher calls each IEventHandler in isolation, so a failing consumer never blocks a payment (hard case #5). The main critique: the AI's first publisher swallowed errors silently and its first events carried a phone number; the final version logs every handler failure and the event carries only a user id.

State. Each of the 8 payment states is a class that overrides only the events section 2.5 allows from it;
the base class refuses the rest, so an illegal transition cannot be written by accident. Final states answer
`AlreadyFinal` instead of `InvalidTransition`, so a duplicate biller callback is ignored rather than treated
as a bug. The main critique of the AI's answer: when asked to build the state machine, it returned `true` or
`false` from each event and kept no history; that cannot tell a harmless duplicate from a real error, so the
final code returns a `TransitionResult` and records every move.

Chain of Responsibility. Each fraud rule is a class that checks one thing and passes the request on only if
it passes; `FraudChainFactory` links the five rules in a fixed, tested order and PayBill holds only the first.
A new rule is one class and one line. The main critique: the chain was built and tested but its registration
was never called in `Program.cs`, so the running application checked nothing until the payment endpoints
wired it in; the API tests now run the real chain so this cannot happen silently again.

Adapter + Factory. Each biller's protocol (REST/JSON, SOAP-style XML, an asynchronous callback, and
ElectroCo v2's piasters and signed requests) sits behind one `IBillerAdapter`, and `BillerAdapterFactory`
returns the adapter for a biller code from one `AddBillerAdapter` registration per biller. A new biller is
one adapter class, one registration line and its configuration (hard case 8), and ElectroCo v2 changed no
payment code (section 7). The main critique of the AI's answer: it mapped uncertain answers to a refusal
(an AquaCo SOAP Fault, and TopUpNet's 408 and 429), which would have refunded money the biller might
already hold; we changed them to `TimedOut`, so the payment becomes Unknown. It also guessed APIs and
configuration keys instead of reading them (`Money`, `GetValue` without its package), which the compiler
caught.
[A: one paragraph for Adapter + Factory.]
## 6. Hard cases and testing (2 pages, A collects, each owner fills their rows)
| # | Hard case | Automated test | Result |
|---|---|---|---|
| 1 | Same payment sent twice | `PayBillIdempotencyTests.SameKeyTwice_CreatesOnePaymentHoldsOnceAndCallsTheBillerOnce`, `TwoIdenticalRequestsAtTheSameMoment_LoserReturnsTheWinnersResult...`, over HTTP: `PaymentsApiTests.HardCase1_SameIdempotencyKeyTwice_SecondReturns200WithTheSameResult_OneCharge` | pass |
| 2 | ElectroCo takes 12 s | `ElectroCoV1AdapterTest.Pay_NoAnswerInTime_ReturnsTimedOut_NotException` (10 s timeout gives `TimedOut`), then `PayBillTimeoutTests.BillerTimesOut_PaymentBecomesUnknown` and `BillerTimesOut_MoneyStaysHeld_NothingSettledOrReleased` | pass |
| 3 | AquaCo refuses | `PayBillBillerAnswerTests.HardCase3_AquaCoRefuses_PaymentEndsRefunded_AndTheHoldIsReleased`, `HardCase3_HistoryGoesThroughFailedBeforeRefunded` | pass |
| 4 | Two payments at once, balance covers one | `WalletConcurrencyIntegrationTests.TwoHoldsAtTheSameMoment_OneSucceedsAndTheOtherGetsInsufficientFunds` | pass (SQL Server) |
| 5 | SMS provider down | `PaymentNotificationHandlerTests.WhenTheSmsProviderIsDown_SmsEndsUndeliveredAndPushStillArrives`, `InProcessEventPublisherTests.Publish_WhenOneHandlerThrows_StillCallsTheOthersAndDoesNotThrow` | pass |
| 6 | TopUpNet callback twice | `TopUpNetCallbackEndToEndTests.DuplicateSuccessCallback_CompletesStoredPaymentOnce`, `TopUpNetCallbackTests.Callback_DuplicateSuccess_CompletesOnce_LogsDuplicateWithReference_AndReturns200` | pass (SQL Server) |
| 7 | Settlement file lists a Failed payment | `ReconcilerTests.Hard_case_7_failed_payment_that_the_biller_settled_is_flagged` | pass |
| 8 | New biller | `NewBillerTests.New_biller_is_added_with_one_adapter_and_one_registration_only`, `NewBillerTests.Domain_and_Application_do_not_depend_on_Infrastructure`; the green commit `dca687d` changes one production file | pass |

- Test totals and **coverage on domain logic** (from the CI coverage gate, minimum 70%): line coverage 95.5% (649 of 679 lines), branch coverage 91.5% (218 of 238 branches), measured on the Domain and Application assemblies. All tests pass in CI; final total: 483 (426 unit, 42 integration on SQL Server, 15 mock biller), on the `final-reports` branch.
- **TDD evidence:** at least 3 features where the commit history shows test, then code, then cleanup:
    Wallet hold: `7a0d3f9` → `d4ce637`, safety rules `a7e671c` → `157053c`; fee strategies: flat `b63ac61` → `6f0d150`, percentage-min `8d27e2b` → `812732f`, tiered internet `7733971` → `7aa3b34`; notification retry: `8cb2d25` → `42a7de5`; hard case #4: `e5325b1` → `6f866cb` (each pair is the failing test commit, then the commit that makes it pass).

## 7. Change request: ElectroCo API v2 (1 page, Ahmed)

**What changed in ElectroCo's API.**

| | v1 | v2 |
|---|---|---|
| Inquiry | `GET /electroco/v1/bills/{meter}` → `meterNumber`, `amountDue`, `billRef` | `GET /electroco/v2/customers/{meterNo}/bill` → `meterNo`, `amountPiasters`, `billId` |
| Payment | `POST /electroco/v1/payments` with `reference`, `meterNumber`, `amount` | `POST /electroco/v2/transactions` with `idempotencyKey`, `meterNo`, `amountPiasters` |
| Result | `status: PAID / REFUSED`, `transactionId`, `errorCode` | `state: SETTLED / DECLINED`, `txnId`, `code` |
| Amounts | pounds (decimal) | piasters (whole number) |
| Security | none | `X-Timestamp` and `X-Signature`: hex HMAC-SHA256 over `METHOD\npath\ntimestamp\nbody`; a bad signature gives 401 |

**How it was absorbed.** A new `ElectroCoV2Adapter` implements the same `IBillerAdapter` as v1, and
`ElectroCoV2Signer` signs every request. Piasters are converted to pounds inside the adapter
(`amountPiasters / 100m`, and back with rounding to whole piasters), so the rest of PayLink still works in
EGP with exact decimals. A v2 refusal code maps to the same `BillerRefusalReason` as v1, a 401 (bad
signature) is `Refused` because ElectroCo rejected the request before processing it, and timeouts and 5xx
stay `TimedOut`. The version is chosen by configuration, `PayLink:Billers:ElectroCo:ApiVersion` (`v1` by
default, `v2` in `docker-compose.yml`), so going back to v1 is a configuration change, not a deployment of
new code.

**Files changed (PR #55, `f6afcb9`).**

| Area | Files |
|---|---|
| Biller Integration (production) | `Billers/ElectroCo/ElectroCoV2Adapter.cs` (new), `Billers/ElectroCo/ElectroCoV2Signer.cs` (new), `Billers/BillerServiceCollectionExtensions.cs` (the `electroco` registration picks v1 or v2) |
| Configuration | `src/PayLink.API/appsettings.json`, `docker-compose.yml` |
| Mock billers | `ElectroCoV2Endpoints.cs` (new), `Program.cs`, `appsettings.json` |
| Tests | `ElectoCoV2AdapterTests.cs` (9), `ElectoCoV2MockTests.cs` (4) |
| Docs | `docs/mock-billers.md`, `docs/prompt-log.md` |

**Proof that no other module changed.** The PR's diff touches no file under `PayLink.Domain`,
`PayLink.Application`, `Payments/`, `Wallets/`, `Fees/`, `Fraud/` or `Notifications/`: 13 files, 630 lines
added, 4 removed, all in the areas above. `NewBillerTests.Domain_and_Application_do_not_depend_on_Infrastructure`
checks that the payment side cannot reference an adapter, and every existing payment and biller test
passed unchanged. TDD evidence: red `d5bd86a` (adapter and mock tests), green `f130cd4`; a missing
`app.MapElectroCoV2()` in the mock made 4 tests fail with 404 until it was added.

## 8. Pipeline and deployment (1.5 pages, Ahmed)

**CI stages** (`.github/workflows/ci.yml`, on every push and pull request; details in
`docs/report/deployment.md`):

| Job | Runs on | Steps |
|---|---|---|
| `build-test` | GitHub-hosted Ubuntu, with a SQL Server 2022 service container | restore; **lint** (`dotnet format --verify-no-changes`); Release build; all tests, including the SQL Server integration tests; **coverage gate**: ReportGenerator on `PayLink.Domain` and `PayLink.Application`, the job fails under 70% line coverage; coverage report uploaded as an artifact |
| `docker` | GitHub-hosted, after `build-test` | builds the API and mock biller images, tagged with the commit SHA |
| `deploy` | self-hosted Windows runner with Docker Desktop, only on a push to `main` | `docker compose up -d --build`, then **health check**: `GET http://localhost:8080/health`, up to 30 tries 5 s apart |

The lint step stopped real pushes twice during the project (formatting), which is why the team now runs
`dotnet format` before every push.

**Rollback.** Before deploying, the job tags the current `paylink-api` and `paylink-mock-billers` images as
`previous`. If the health check never succeeds, it prints the API's last 50 log lines, tags `previous` back
as `latest`, restarts the stack with `docker compose up -d --no-build`, and fails the job so the team sees
it. Limit: database migrations run when the API starts and are not rolled back, so a rollback is only safe
when the new migration is additive (as all ours are).

**Deployment comparison.**

| | Local (chosen): self-hosted runner, Docker Compose | Cloud option 1: Azure Container Apps + Azure SQL Database | Cloud option 2: AWS ECS on Fargate + Amazon RDS for SQL Server |
|---|---|---|---|
| Cost | No hosting bill; uses a team laptop | Pay per use for containers; Azure SQL has small serverless tiers | Pay per running task; RDS for SQL Server includes a SQL Server licence, the most expensive option |
| Scaling | One machine, no scaling | Scales containers on HTTP load, including to zero | Scales tasks with service auto scaling; more setup (load balancer, VPC) |
| Risk | Deploys stop when the laptop or runner is off; no TLS; single point of failure | Managed TLS, backups and patching; moderate setup | Most control and most to configure; easy to misconfigure networking and IAM |
| Fit for PayLink | Enough for the course: real CI/CD, health check and rollback at zero cost | Best next step: same containers, SQL Server-compatible database, least change | Good if the team already used AWS; heavier than needed now |

For this phase the local deployment was chosen because it costs nothing and still exercises every CI/CD
stage. For production we would move to option 1: the compose services map directly to container apps, and
the EF Core migrations run unchanged against Azure SQL.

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
 
- **Accounts:** customer registration (FR-1) exists, but upgrading to Verified and account blocking
  (FR-2, FR-21) were not built, so every customer stays Basic. The payment API does not check that the
  paying customer is registered.
- **Fraud ports:** account block and service status run on stand-ins, so the fraud rules always see an
  unblocked customer and an active service. The verification level and the customer phone number are
  read from the account tables.
- **Biller Catalog:** `IBillerCatalog` exists without a database implementation; admin editing of
  billers, fees and limits (FR-6, FR-24) is not available.
- **Ledger audit fields:** `created_by` and `reason` are not yet stored on ledger rows.
- **Notifications:** processed event ids and retry state live in memory (lost on restart); retries
  are immediate, without a delay; the push recipient is a placeholder.
- **Performance:** the SYSTEM wallet is updated by every settlement and will be a hot row under load;
  conflicts are retried, but this was not measured against the 100 payments per second target.
- **No login:** the payment API takes the customer id in the request body, because authentication was
  not built. Anyone who can reach the API could pay from a wallet if they know its id and owner.
- **Payment events are not published yet:** Notifications and its tests are ready, but PayBill does not yet
  call `IEventPublisher` after each saved transition, so no SMS or push is sent for a real payment.
- **Retries for Unknown payments (FR-13):** the status checks after 1, 5 and 15 minutes (Command pattern)
  were not built; an Unknown payment waits for a callback or for reconciliation.
- **One transaction:** a payment's state change and the wallet movement are saved in separate steps, not one
  transaction. A crash between them could leave, for example, money held on a payment still in Initiated.
- **Biller Catalog stand-in:** three fixed services (electricity, water, mobile top-up) until the catalog
  has a database implementation.
- **Fees from configuration are read once at startup;** a change needs a restart (FR-24 asks for editing
  without redeploying). Electricity and water share one fee value, and internet supports two tiers.
- **Cairo day:** if the server has no time zone data, the daily limit falls back to UTC+2, one hour off in
  summer time; the runtime image needs `tzdata`.
- **Broker:** Notifications and Reconciliation still use the in-process publisher; the move to a message
  broker (ADR-002) was not made.
- **Biller Integration:** the TopUpNet callback is not signed or authenticated, so anyone who can reach
  the API and knows a reference could complete a payment. TopUpNet has no inquiry endpoint, so inquiry
  returns Unavailable. NetCo (daily batch CSV) was not integrated. An unknown biller code makes PayBill
  throw (a 500) instead of rejecting the payment. Adapters use one `HttpClient` each, created at startup,
  not `IHttpClientFactory`. The ElectroCo signing secret has a development value in `appsettings.json`.
- **Reconciliation:** `Reconciler.Compare` works on data in memory; nothing yet downloads the settlement
  CSV, runs it daily or stores the report, and differences are not turned into support tasks.
- **Deployment:** deploys need the self-hosted runner and Docker Desktop to be running on one laptop; the
  images built by the `docker` job are not pushed to a registry, so the deploy job builds them again; a
  rollback restores images but not the database schema; and the compose API runs in the Development
  environment so the OpenAPI page (`/scalar/v1`) is available for testing, which must be switched off for
  a real deployment.
- [A: biller, reconciliation and deployment gaps]
 
