# Observer pattern: payment notifications

## Problem
When a payment completes or fails, several things must happen: customer SMS and push
messages, the agent commission, an audit record. If the payment code calls each of them
directly, it depends on all of them, and a crash in one (for example the SMS provider)
can break the payment itself. Hard case #5 forbids that.

## Code before
(Write a short example where the payment's completion method calls the SMS sender, the
push sender and the audit log one after another.)

## AI refactoring prompt and answer
(Paste your real prompt. Summarize the answer: DomainEventPublisher, IPaymentEventObserver,
NotificationObserver.)

## My critique of the AI answer
- The publisher swallows every exception with an empty catch. This protects the payment,
  but it hides real bugs. A later improvement is to log the failure.
- Notifications are not saved anywhere yet, so an app restart loses retry state.
- Retries run immediately, one after another; delayed retries need a background worker.
- (Add anything you changed or rejected yourself.)

## Final code
`src/PayLink.Domain/Notifications/`: DomainEvent, PaymentEvents, IPaymentEventObserver,
DomainEventPublisher.
`src/PayLink.Application/Notifications/`: NotificationObserver, NotificationSender,
MessageTemplates.

## Where it lives
| Pattern | Folders |
|---|---|
| Observer | `src/PayLink.Domain/Notifications/`, `src/PayLink.Application/Notifications/`, `tests/PayLink.UnitTests/Notifications/` |