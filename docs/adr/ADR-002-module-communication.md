# ADR-002: How modules communicate

- **Status:** Agreed
- **Date:** 2026-12-10
- **Deciders:** Team PayLink (author: Teammate B, architecture lead)

## Context
Modules must cooperate on a payment (fraud checks, wallet hold, fee calculation, biller call, notification). Some steps must complete in order and return an answer; others only need to be announced. A failed SMS must never stop a payment from completing (hard case 5), and payment state transitions must follow the life cycle in section 2.5 and no other.

## Options considered

### Option 1: Direct class-to-class calls everywhere
- Pros: fastest to write.
- Cons: modules become tangled; hard to fake in tests; teammates cannot work in parallel without waiting for each other's code.

### Option 2: Interfaces for commands/queries plus events for announcements (chosen)
- Commands and queries are synchronous calls through interfaces (`IWalletService`, `IFeeCalculator`, `IBillerAdapter`, `IFraudRule`) inside the process.
- Payment events (for example PaymentCompleted, PaymentFailed) are published after a state change. First through an in-process publisher, then through RabbitMQ for Notifications and Reconciliation.
- Pros: interfaces let teammates code against fakes; events decouple receivers; moving from in-process to broker does not change the publisher's code.
- Cons: events are eventually consistent; more moving parts once the broker is added.

### Option 3: Everything asynchronous over a broker from the start
- Pros: maximum decoupling.
- Cons: simple money steps such as a hold become asynchronous and harder to reason about and debug; slower to build; harder to guarantee ordering and atomicity.

## Decision
Use **synchronous interface calls for the money path** and **events for announcements**.

Rules:
1. **State transitions are synchronous and owned by Payment Processing.** Only the Payment module changes a payment's state, through its state machine. The broker is never inside the payment life cycle; it carries events published after a transition is saved.
2. **Events are published after the state change is committed**, so receivers never see a state that was rolled back.
3. **Reconciliation never changes a payment directly.** When it finds that the biller did or did not receive an Unknown payment, it sends a command to Payment Processing ("resolve as paid" or "resolve as failed"), which applies it through the state machine (`Unknown -> Completed` or `Unknown -> Failed`).
4. **Handlers must be idempotent**, because a broker can deliver a message more than once. Resolving an already final payment is ignored and logged (same idea as hard case 6).
5. A failure in a notification handler never rolls back or blocks the payment.

## Consequences
- Positive: SMS or reconciliation problems cannot block payments; adding a new listener means subscribing to events with no change to Payments.
- Negative: notifications arrive slightly after the payment; teams must design idempotent handlers and handle redelivery.

