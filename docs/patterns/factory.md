# Factory pattern: biller adapter selection

## Problem

Once every biller has its own adapter (see `adapter.md`), something must choose the right one for a
payment. A `switch` on the biller code inside `PayBillService` would mean that adding a biller edits
the payment flow. Hard case 8 forbids that: a new biller must need only a new integration and
configuration (NFR-04: zero production changes outside Biller Integration and configuration).

The adapters also need their configuration (base URL, the 10 s timeout, TopUpNet's callback URL,
ElectroCo's API version and signing secret), and the payment flow should not know any of it.

## Code before

The first version (`95b6976`, 14 Dec) built a fixed dictionary inside one registration method:

```csharp
services.AddSingleton<IBillerAdapterFactory>(_ =>
    new BillerAdapterFactory(new Dictionary<string, IBillerAdapter>
    {
        ["electroco"] = new ElectroCoV1Adapter(new HttpClient { BaseAddress = new Uri(electroUrl) }, timeout),
        ["aquaco"]    = new AquaCoAdapter(new HttpClient { BaseAddress = new Uri(aquaUrl) }, timeout),
        ["topupnet"]  = new TopUpNetAdapter(new HttpClient { BaseAddress = new Uri(topUpUrl) }, timeout, topUpCallbackUrl)
    }));
```

The payment flow already depended only on the factory, but a new biller still had to edit this
dictionary, which lists every other biller. Hard case 8 asked for a change that touches nothing
that already works.

## AI prompts and answers

| Step | Tool | Prompt (as logged in `docs/prompt-log.md`) | Answer |
|---|---|---|---|
| First factory, 14 Dec | Antigravity (Gemini 4 Hydrogen) | Build `BillerAdapterFactory` and `AddBillerAdapters` | Case-insensitive factory that returns null for unknown codes, plus DI registration |
| Hard case 8, 18 Dec | Claude (Sonnet 5.5) | "A new biller must be added with only a new integration and configuration. Here are the AddBillerAdapters extension, BillerAdapterFactory, IBillerAdapter and appsettings. No changes outside Infrastructure and tests." | Refactored the registration into `AddBillerAdapter(code, factory)`; wrote a test that adds a fake NewCo biller and an assembly-reference check for the layering; gave the `git diff --stat` as evidence |

## My critique of the AI answer

- **Guessed configuration (first factory).** The AI guessed the configuration keys and read them
  with `GetValue`, which needs the `Microsoft.Extensions.Configuration.Binder` package; the code did
  not compile. I switched to the section indexer (`billers["ElectroCo:BaseUrl"]`) and the real key
  `PayLink:Billers:LiveBillerTimeoutSeconds`, and every missing key now fails at startup with its full
  name instead of a null reference later.
- **Kept simple on purpose.** The hard case 8 answer did not scan assemblies or use reflection to find
  adapters; one explicit `AddBillerAdapter` call per biller is enough for four billers and is easy to
  read and test. I accepted it after all 371 tests passed.
- **Version choice belongs to the registration, not the factory.** For ElectroCo v2 the choice
  between `ElectroCoV1Adapter` and `ElectroCoV2Adapter` is made from `ElectroCo:ApiVersion` inside the
  `electroco` registration. The factory and the payment flow did not change.
- **Leftovers and limits.** The v2 answer left `// NEW (v2)` and `// CHANGED` comments in
  `BillerServiceCollectionExtensions.cs`; they describe the diff, not the code, and should be removed.
  Two biller registrations with the same code are only detected when the factory is first built
  (`ToDictionary` throws), and an unknown biller code makes `PayBillService` throw
  `InvalidOperationException` (a 500), not a clear rejection.

## Final design

```text
PayBillService / BillInquiryService
   └─ IBillerAdapterFactory.GetAdapter("electroco")    (case-insensitive, null when unknown)
         └─ BillerAdapterFactory                        (built once, from every registration)
               ▲
   AddBillerAdapters(config)                            (Infrastructure, reads PayLink:Billers)
      ├─ AddBillerAdapter("electroco", ...)  v1 or v2 from ElectroCo:ApiVersion
      ├─ AddBillerAdapter("aquaco", ...)
      └─ AddBillerAdapter("topupnet", ...)
   AddBillerAdapter("newco", ...)                       the only line a new biller adds
```

| Factory role | Class |
|---|---|
| Factory interface (used by Application) | `IBillerAdapterFactory` |
| Concrete factory | `BillerAdapterFactory` |
| Products | the `IBillerAdapter` implementations |
| Registration | `AddBillerAdapters`, `AddBillerAdapter`, `BillerAdapterRegistration` |

The key lines (`src/PayLink.Infrastructure/Billers/BillerServiceCollectionExtensions.cs`):

```csharp
services.AddSingleton<IBillerAdapterFactory>(sp =>
    new BillerAdapterFactory(sp.GetServices<BillerAdapterRegistration>()
        .ToDictionary(r => r.Code, r => r.Create(sp), StringComparer.OrdinalIgnoreCase)));

services.AddBillerAdapter("aquaco", _ => new AquaCoAdapter(new HttpClient { BaseAddress = new Uri(aquaUrl) }, timeout));
services.AddBillerAdapter("topupnet", _ => new TopUpNetAdapter(new HttpClient { BaseAddress = new Uri(topUpUrl) }, timeout, topUpCallbackUrl));

/// Registers one biller. This is the only thing a new biller adds, besides its adapter class and config.
public static IServiceCollection AddBillerAdapter(this IServiceCollection services, string code, Func<IServiceProvider, IBillerAdapter> create)
{
    services.AddSingleton(new BillerAdapterRegistration(code, create));
    return services;
}
```

## Evidence for the modifiability target (hard case 8)

- **Red, then green:** `a092f01` (test: a new biller needs only an adapter and registration) →
  `dca687d` (per-biller registration).
- `NewBillerTests.New_biller_is_added_with_one_adapter_and_one_registration_only` adds a fake NewCo
  biller with a single `AddBillerAdapter("NewCo", ...)` call and checks that the factory returns it
  while ElectroCo, AquaCo and TopUpNet are untouched and an unknown code returns null.
- `NewBillerTests.Domain_and_Application_do_not_depend_on_Infrastructure` checks that the payment
  side cannot reach a concrete adapter.
- `BillerAdapterFactoryTests` (4): lookup by code, case-insensitivity, unknown code.
- Diff stat of the green commit `dca687d`: one production file, no payment, wallet, fee or fraud file.

```text
 .../Billers/BillerServiceCollectionExtensions.cs   | 23 ++++++++++++++--------
 1 file changed, 15 insertions(+), 8 deletions(-)
```

## Where it lives

| Pattern | Folders |
|---|---|
| Factory | `src/PayLink.Application/Billers/IBillerAdapter.cs` (`IBillerAdapterFactory`), `src/PayLink.Infrastructure/Billers/BillerAdapterFactory.cs`, `src/PayLink.Infrastructure/Billers/BillerServiceCollectionExtensions.cs`, `tests/PayLink.UnitTests/Billers/NewBillerTests.cs`, `tests/PayLink.UnitTests/Billers/BillerAdapterFactoryTests.cs` |
