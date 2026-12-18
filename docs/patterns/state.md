# State pattern: payment life cycle

## Problem
A payment moves through 8 states (section 2.5 of the brief), and only some moves are allowed:

| From | Event | To |
|---|---|---|
| Initiated | fraud checks pass and funds are held | FundsHeld |
| Initiated | a fraud check fails or funds are insufficient | Rejected |
| FundsHeld | request sent to the biller | SentToBiller |
| SentToBiller | biller confirms | Completed |
| SentToBiller | biller refuses | Failed |
| SentToBiller | no answer within the timeout | Unknown |
| Unknown | later confirmed (callback, retry, settlement file) | Completed |
| Unknown | later refused, or reconciliation finds no payment | Failed |
| Failed | hold released to the wallet | Refunded |

Completed, Rejected and Refunded are final. Failed is not final: the money still has to go back.
Unknown is never refunded directly, because the biller may have received the money (hard case 2).
FR-11 says no other transition may ever happen. A wrong move here loses or double-spends real money.

## Code before (the naive version)
```csharp
public void Apply(string evt)
{
    if (Status == "Initiated" && evt == "approve") Status = "FundsHeld";
    else if (Status == "Initiated" && evt == "reject") Status = "Rejected";
    else if (Status == "FundsHeld" && evt == "send") Status = "SentToBiller";
    else if ((Status == "SentToBiller" || Status == "Unknown") && evt == "success") Status = "Completed";
    else if (Status == "SentToBiller" && evt == "timeout") Status = "Unknown";
    else if (Status == "Failed" && evt == "refund") Status = "Refunded";
    // ... forgot "refuse" from Unknown; nothing stops Status = "Refunded" being set from anywhere
    else throw new InvalidOperationException();
}
```
Every rule sits in one long `if/else`, a forgotten line silently allows or blocks a move, the status
is a public string anyone can overwrite, a final state and a wrong move look the same to the caller,
and nothing records the history support needs (FR-20).

## AI prompts and answers
- The state machine was built on 15 Dec, test first, in groups: the 10 allowed transitions (`b08a3fb`),
  final states answering `AlreadyFinal` (`bb193e6`) and history on every transition (`842e5c5`).
  The prompts of that session were not saved.
- Prompt (18 Dec, asked again while writing this note, to compare an AI answer with the final design):
  "i want to implement the payement lifecycle using the state pattern, each state should only allow the
  stated trasitions and refuse everything else, please write tests first the green commit"
- Answer: Claude first pointed out that the state machine already existed on `main` and refused to add
  a second copy to the repository, then answered in the chat: tests first (happy path, timeout to
  Unknown, refusal to Failed then Refunded, skipping a step is refused, a final state refuses every
  event), with each event returning `true` or `false`. The answer was stopped before the implementation
  part, because the real code already existed.

## My critique of the AI answer
- **`true` / `false` is not enough.** The 18 Dec answer returned a bool for each event, so a duplicate
  callback on a Completed payment (normal, hard case 6) and a real wrong move (a bug) look the same.
  The final code returns `TransitionResult` with `Applied`, `InvalidTransition` or `AlreadyFinal`.
- **No history and no reason.** The answer's events took no reason and kept no history; the final code
  records every move in `PaymentStatusHistory` (FR-20) and passes the rejection or refusal reason.
- **Diagram and code disagreed.** The class diagram from Phase 1 has 6 states; the brief has 8
  (Unknown and Refunded were missing). The code follows the brief, and the difference is recorded
  in the decisions table.
- **"Refuse by default" instead of "allow by list".** The base class refuses every event, and each
  state overrides only the events it allows. A transition that nobody wrote is therefore refused,
  so FR-11 holds by construction instead of by remembering every case.
- **Wrong move vs. already finished.** The first green step (10 transition tests) only knew
  "allowed" or "refused". A duplicate TopUpNet callback on a Completed payment is normal (hard case 6)
  and must be ignored, while a real wrong move is a bug, so a later group of tests added
  `AlreadyFinal` for final states and kept `InvalidTransition` for the rest.
- **Results, not exceptions.** A refused move returns a `TransitionResult` instead of throwing,
  the same rule as `IWalletService` and `IPaymentResolver`: business outcomes are values the caller
  must look at.
- **Two diagrams, one flow.** The sequence diagram shows Failed then Refunded in one step, the state
  diagram keeps Failed non-final. Both match the code: release the hold, then `MarkRefunded`, and
  PayBill only marks Refunded if the release really succeeded.
- **Where it lives.** The states are the aggregate's own rules with no outside dependency, so they
  live in Domain, not Application (Application only holds ports to the outside world).

## Final design
```text
PayBillService / PaymentResolver
   └─ payment.ApplyBillerSuccess(at)          (Payment = context)
         └─ _state.ApplyBillerSuccess(this, at)
               ├─ SentToBillerState  -> Move(payment, new CompletedState())   Applied
               ├─ UnknownState       -> Move(payment, new CompletedState())   Applied
               ├─ CompletedState     -> refused                               AlreadyFinal
               └─ InitiatedState ... -> refused (base class default)          InvalidTransition
```

| State role | Class |
|---|---|
| Context | `Payment` (holds `_state`, forwards the 7 events, exposes `Status` and `History`) |
| State interface | `IPaymentState` (`ApproveAndHoldFunds`, `Reject`, `SendToBiller`, `ApplyBillerSuccess`, `ApplyBillerRefusal`, `MarkUnknown`, `MarkRefunded`) |
| Shared default | `PaymentStateBase` (refuses everything; `IsFinal` chooses `AlreadyFinal`; `Move` records history) |
| Concrete states | `InitiatedState`, `FundsHeldState`, `SentToBillerState`, `UnknownState`, `FailedState`, `CompletedState`, `RejectedState`, `RefundedState` |
| Result | `TransitionResult` with `TransitionStatus { Applied, InvalidTransition, AlreadyFinal }` |
| History | `PaymentStatusHistory(From, To, Reason, OccurredAt)`, one row per move |

Every move goes through `Move`, which adds the history row and switches the state in one place.
The time is passed in (`at`), never read from the clock, so tests control it. For the database the
state is stored as text and rebuilt with `StateFor(status)` when a payment is loaded.

Adding a state (for example a future "Reversed") means one new class, the event methods it allows,
and one line in `StateFor`. No existing state changes.

## Tests
- `PaymentTransitionTests`: each of the allowed moves of section 2.5
- `PaymentRefusedTransitionTests`: moves that are not allowed answer `InvalidTransition` and change nothing
- `PaymentFinalStateTests`: Completed, Rejected and Refunded answer `AlreadyFinal` to every event
- `PaymentHistoryTests`: every move adds one history row with from, to, reason and time
- `PaymentStateMappingTests`: the stored text maps back to the right state class
- PayBill tests (`tests/PayLink.UnitTests/Payments/PayBill/`) use the states end to end: timeout ends
  in Unknown with money held (hard case 2), biller refusal ends Failed then Refunded (hard case 3)

## Where it lives
| Pattern | Folders |
|---|---|
| State | `src/PayLink.Domain/Payments/` (`Payment.cs`, `IPaymentState.cs`, `PaymentStateBase.cs`, `PaymentStates.cs`, `TransitionResult.cs`, `PaymentStatusHistory.cs`), `tests/PayLink.UnitTests/Payments/` |