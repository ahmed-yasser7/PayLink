# ADR-001: Architecture style

- **Status:** Agreed
- **Date:** 2026-12-10
- **Deciders:** Team PayLink (author: Teammate B, architecture lead)

## Context
PayLink holds customers' money and integrates with billers that use different protocols (REST/JSON, SOAP-style XML, asynchronous callbacks, batch CSV). Requirements that drive this decision:
- Adding a biller, or moving ElectroCo to API v2, must change only the Biller Integration module and configuration (modifiability target).
- A biller outage must not stop payments to other billers (resilience target).
- Money movements must be correct: zero double charges, zero negative balances.
- The team has about 12 working days, three people, and must also evolve Notifications and Reconciliation to an event-driven style.

## Options considered

### Option 1: Layered monolith
Controllers, services, repositories in one deployable.
- Pros: simplest to build and debug; one deployment.
- Cons: business logic tends to depend on the database and on biller details, so a biller change can leak into other layers; weaker enforcement of module boundaries.

### Option 2: Hexagonal modular monolith (chosen)
One deployable, split into modules. Business logic sits in the centre and reaches the outside world (database, billers, SMS) only through ports, with adapters plugged in.
- Pros: billers, persistence and notification channels are replaceable behind ports; modules can be tested with fakes; clear boundaries make it possible to extract modules later; atomic transactions stay simple.
- Cons: more interfaces and mapping code than a layered design; the whole system scales as one unit.



## Decision
Build a **hexagonal modular monolith** first. Evolve only **Notifications and Reconciliation** to an event-driven style through a message broker (see ADR-002), because they are the modules that gain most from being decoupled.

## Consequences
- Positive: ElectroCo v2 and new billers are absorbed by changing adapters only; modules can be developed in parallel against fakes; the money path stays in one process.
- Negative: no independent scaling of Payments; discipline is needed to keep module boundaries (no reaching into other modules' internals).

