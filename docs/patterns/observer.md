# Observer pattern: payment notifications
 
## Problem
When a payment changes state (completed, failed, refunded...), several things must happen:
an SMS and a push message to the customer, and later audit and reconciliation records. If the
payment code calls each of them directly, Payment Processing depends on every one of them, and a
crash in one (for example the SMS provider being down) can break the payment itself.
Hard case #5 forbids that: the payment must complete even when SMS is down.
 
## Code before (the naive version)
```csharp
public async Task CompleteAsync(Payment payment)
{
    payment.MarkCompleted();
    await _payments.SaveChangesAsync();
 
    _sms.Send(phone, "Your payment was completed");   // throws if the SMS provider is down
    _push.Send(customerId, "Your payment was completed");
    _audit.Write(payment);
}
```
The payment module knows every consumer, and an SMS exception after the save reaches the caller
even though the payment is already completed.
 
## AI prompts and answers
- Prompt (step-by-step session in which Claude proposed the design): "all green go cycle 3b".
  Answer: a `DomainEventPublisher` (subject) with `IPaymentEventObserver` observers, its own
  `PaymentCompletedEvent` / `PaymentFailedEvent` carrying the customer's phone number, and a
  `NotificationObserver` that sends SMS and push through a retrying `NotificationSender`.
- After the team contract was agreed (ADR-002), the design was redone against it: one
  `PaymentStateChanged` event, `IEventPublisher` and `IEventHandler<T>`.
 
## My critique of the AI answer
- **Errors were hidden.** The first publisher wrapped each observer in an empty `catch`. That
  protected the payment but swallowed real bugs. The final `InProcessEventPublisher` still isolates
  each handler, but logs every failure with the handler name and event id.
- **It invented its own events.** The first version defined events that did not match the team
  contract, and put the customer's phone number inside the event. ADR-002 says events carry no
  personal data. The handler now receives `CustomerUserId` and asks `ICustomerContactPort` for the
  phone.
- **It was never switched on.** The first plan built the publisher and the handler but did not
  register them in the app (`AddNotifications()` was not called in `Program.cs`). Found with a grep
  and fixed.
- **Known limits that remain:** processed event ids and retry state live in memory (lost on
  restart); retries are immediate, without a delay; the push recipient is `user:<id>` because real
  device tokens are out of scope.
 
## Final design
```text
Payment Processing
   └─ IEventPublisher.PublishAsync(PaymentStateChanged)      (after the state is saved)
         └─ InProcessEventPublisher                          (subject)
               ├─ PaymentNotificationHandler                 (observer: SMS + push)
               └─ later: audit, reconciliation handlers      (observers)
```
 
| Observer role | Class |
|---|---|
| Subject | `InProcessEventPublisher` (implements `IEventPublisher`) |
| Observer interface | `IEventHandler<TEvent>` |
| Concrete observer | `PaymentNotificationHandler` |
| Event | `PaymentStateChanged` |
 
The handler filters on `ToStatus` (receipt for Completed, reason for Rejected / Failed / Refunded,
"being processed" for Unknown), ignores repeated `EventId`s, and sends SMS then push. A dead SMS
provider ends as `Undelivered` after 4 attempts, and the push still arrives.
 
## Tests
- `PaymentNotificationHandlerTests`: messages per status, duplicate event handled once, no phone
  means push only, **hard case #5** (SMS down: SMS undelivered, push sent)
- `InProcessEventPublisherTests`: every handler called; a throwing handler does not stop the others
  and `PublishAsync` returns normally (the payment still completes)
- `NotificationRegistrationTests`: the container builds the publisher and the handler
 
## Where it lives
| Pattern | Folders |
|---|---|
| Observer | `src/PayLink.Application/Notifications/`, `src/PayLink.Infrastructure/Messaging/`, `src/PayLink.Infrastructure/Notifications/`, `tests/PayLink.UnitTests/Notifications/`, `tests/PayLink.UnitTests/Messaging/` |
 