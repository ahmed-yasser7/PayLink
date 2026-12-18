# Adapter pattern: biller integration

## Problem

PayLink pays billers that look nothing alike:

| Biller | Protocol | Behaviour that differs |
|---|---|---|
| ElectroCo v1 | REST, JSON | Inquiry by meter number; amounts in pounds; errors as `EC-xxx` codes |
| ElectroCo v2 | REST, JSON | New field names (`meterNo`, `idempotencyKey`, `state`), amounts in **piasters**, every request signed with HMAC-SHA256 |
| AquaCo | SOAP-style XML over HTTP | Slow (3 s), its own field names (`CustomerCode`, `TxnId`) and result codes (`A-101`, `A-207`, `A-300`), refuses payments above the bill |
| TopUpNet | REST, JSON, asynchronous | Answers `202 ACCEPTED`, then calls our callback later; has no inquiry endpoint |
| NetCo | Daily batch CSV | Optional, not integrated |

If the payment flow spoke each protocol itself, every new biller or API version would edit
`PayBillService`, and ElectroCo's v2 change (field names, units, signing) would ripple into payment,
fee and wallet code. The flow also has to treat "no answer" the same way for every biller: the
payment becomes Unknown and the money stays held (hard case 2), never Failed.

## Code before

There was never a version of the payment flow without the port: the contract `IBillerAdapter` was
agreed first, in the team contracts (`91f5ac5`, 11 Dec), and each adapter was written against it
test first. What the port prevents is the naive version below, which is what the payment flow would
look like with the protocols inside it:

```csharp
// Naive: the payment flow knows every biller's wire format.
if (billerCode == "electroco")
{
    var res = await http.PostAsJsonAsync("/electroco/v1/payments", new { reference, meterNumber, amount });
    status = res.IsSuccessStatusCode ? "PAID" : "REFUSED";          // a 503 or a timeout becomes a refusal
}
else if (billerCode == "aquaco")
{
    var xml = $"<SubmitPaymentRequest><CustomerCode>{code}</CustomerCode>...";
    status = ParseResultCode(await PostXml(xml)) == "0" ? "PAID" : "REFUSED";
}
else if (billerCode == "topupnet") { /* 202, then wait for a callback ... */ }
```

Every new biller adds a branch to the payment code, units and error codes leak into it, and a
timeout is easily mistaken for a refusal, which would release the hold and refund money the biller
may already have.

## AI prompts and answers

All prompts are recorded in `docs/prompt-log.md` (Ahmed's rows, 14 to 18 Dec).

| Step | Tool | Prompt (as logged) | Answer |
|---|---|---|---|
| ElectroCo v1 | Antigravity (Gemini 4 Hydrogen) | Structured prompt: build the ElectroCo v1 adapter test-first, wire DTOs private to the adapter folder | Red commit with about 15 tests, then the adapter. Timeouts, 5xx and dropped connections return `TimedOut` |
| AquaCo, step 0 | Antigravity | Read the repo, summarise the AquaCo contract, then stop and wait for confirmation | Correct contract summary (endpoint, XML shapes, error codes, switches) with 4 assumptions |
| AquaCo, red and green | Antigravity | Confirmed decisions, red commit then green commit, one-line messages | 18 test methods (30 cases), adapter with private DTOs and `DtdProcessing.Prohibit`, registration, config |
| TopUpNet, step 0 | Antigravity | Read repo and mock, find what exists for completing a payment, stop and wait | Found the existing `IPaymentResolver`, summarised the mock contract, proposed the callback route and responses |
| TopUpNet, red and green | Antigravity | Confirmed decisions; the hard case 6 test must assert the duplicate log | Adapter, `POST /api/callbacks/topupnet`, 240 unit and 10 integration tests passing |
| ElectroCo v2 | Claude | New field names, piasters, HMAC-SHA256 signing. Red tests first, then a v2 adapter behind the same `IBillerAdapter`, v2 mock endpoints, and a config switch for v1 or v2 without touching the payment flow | `ElectroCoV2Adapter`, `ElectroCoV2Signer`, `/electroco/v2` mock endpoints, `PayLink:Billers:ElectroCo:ApiVersion` (default v1) |

The "step 0" prompts were deliberate: the AI first had to read the repository and stop, so its
assumptions could be corrected before any code was written.

## My critique of the AI answer

- **Wrong refusal mapping (risky).** For AquaCo, the AI proposed that a SOAP `<Fault>` on a payment
  means `Refused`. That would release the hold and refund the customer, although a Fault does not
  prove the biller missed the payment. I changed it to `TimedOut`, so the payment becomes Unknown and
  waits for a status check or reconciliation.
- **Same mistake for TopUpNet.** It mapped every `4xx` to `Refused`. `408 Request Timeout` and
  `429 Too Many Requests` do not say the biller refused, so they became `TimedOut`.
- **Guessed APIs instead of reading them.** In the ElectroCo v1 adapter it guessed the `Money` API;
  I corrected the calls to match `Money.cs`.
- **A stub that would hide a missing implementation.** For the callback it suggested registering a
  stub `IPaymentResolver` in `Program.cs`. I rejected it: a stub would make the app start and silently
  ignore real callbacks.
- **Missing tests.** I added tests for DTD processing (XML external entities), fast tests (no real
  3 s wait) and `TxnId` forwarding.
- **Useful find.** While reading the config, the AI found the `ElectoCo` typo in `appsettings.json`
  and compose (the code reads `ElectroCo:BaseUrl`). It only reported it; I fixed it in its own commit.
- **v2 mock routes never mapped.** The v2 answer added the mock endpoints but not
  `app.MapElectroCoV2()` in the mock's `Program.cs`, so 4 mock tests failed with 404. Fixed and
  covered by the mock tests.
- **Known limits I accepted:** the TopUpNet callback is not signed, and `InquireAsync` for TopUpNet
  returns `Unavailable` because the biller has no inquiry endpoint.

## Final design

```text
PayBillService / BillInquiryService           (Application, knows only the port)
   └─ IBillerAdapterFactory.GetAdapter(code)  (Factory pattern, see factory.md)
         └─ IBillerAdapter                    (target interface)
               ├─ ElectroCoV1Adapter          REST/JSON, pounds
               ├─ ElectroCoV2Adapter          REST/JSON, piasters, ElectroCoV2Signer (HMAC-SHA256)
               ├─ AquaCoAdapter               SOAP-style XML
               └─ TopUpNetAdapter             async JSON; result arrives at POST /api/callbacks/topupnet
```

| Adapter role | Class |
|---|---|
| Target interface | `IBillerAdapter` (`InquireAsync`, `PayAsync`, `QueryStatusAsync`) |
| Adapters | `ElectroCoV1Adapter`, `ElectroCoV2Adapter`, `AquaCoAdapter`, `TopUpNetAdapter` |
| Adaptees | the billers' HTTP APIs (served by `PayLink.MockBillers` in development and tests) |
| Client | `PayBillService`, `BillInquiryService` |

Rules every adapter follows (written on the port):

- Amounts in and out are `Money` in pounds; piasters are converted inside the v2 adapter only.
- Biller error codes become a `BillerRefusalReason`; the raw code is kept in `RawCode` for logs.
- The 10 s timeout comes from `PayLink:Billers:LiveBillerTimeoutSeconds`. No answer, a network error
  after sending, or an unclear reply returns `TimedOut`, never an exception.
- The wire format (DTOs) is private to each adapter's folder.

The key lines of the AquaCo adapter, where the critique above changed the behaviour:

```csharp
var res = await SendAsync(op, ct);

// Anything unclear after the request may have been sent => TimedOut (payment becomes Unknown).
var dto = res is { Status: HttpStatusCode.OK } ? ParseSubmitPayment(res.Value.Body) : null;
if (dto is null || string.IsNullOrWhiteSpace(dto.ResultCode))
{
    return new BillerPaymentResult(BillerPaymentStatus.TimedOut, null, null, null);
}

return dto.ResultCode == "0"
    ? new BillerPaymentResult(BillerPaymentStatus.Paid, dto.ReceiptNo, null, null)
    : new BillerPaymentResult(BillerPaymentStatus.Refused, null, MapReason(dto.ResultCode), dto.ResultCode);
```

## Tests and evidence

- **TDD commits (failing test, then code):** ElectroCo v1 `54bc57f` → `f2a4034`; AquaCo
  `abb7e1e` → `030d5ad`; TopUpNet `a9f294e` → `4d74d19`; ElectroCo v2 `d5bd86a` → `f130cd4`.
- `ElectroCoV1AdapterTest` (10), `AquaCoAdapterTests` (18), `TopUpNetAdapterTests` (16),
  `ElectoCoV2AdapterTests` (9) and `ElectoCoV2MockTests`.
- **Hard case 2:** `ElectroCoV1AdapterTest.Pay_NoAnswerInTime_ReturnsTimedOut_NotException`.
- **Hard case 6:** `TopUpNetCallbackEndToEndTests.DuplicateSuccessCallback_CompletesStoredPaymentOnce`
  runs the real endpoint, resolver and SQL Server: the second callback is ignored.
- **ElectroCo v2 change request:** PR #55 changed no payment, wallet, fee or fraud file. The
  production changes are two new adapter files, the registration and configuration (see section 7 of
  the final report).

## Where it lives

| Pattern | Folders |
|---|---|
| Adapter | `src/PayLink.Application/Billers/IBillerAdapter.cs`, `src/PayLink.Infrastructure/Billers/ElectroCo/`, `.../AquaCo/`, `.../TopUpNet/`, `src/PayLink.API/Callbacks/`, `tests/PayLink.UnitTests/Billers/` |
