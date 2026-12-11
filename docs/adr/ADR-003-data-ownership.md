# ADR-003: Who owns which data

- **Status:** Agreed
- **Date:** 2026-12-10
- **Deciders:** Team PayLink (author: Teammate B, architecture lead)

## Context
The ledger is the source of truth for money: a balance is the sum of its ledger entries and is never overwritten directly. Capturing a hold, crediting the fee income and crediting the agent commission must succeed or fail together. Two payments from the same wallet at the same moment must not drive the balance negative (hard case 4). Every money movement must have an audit record.

## Options considered

### Option 1: Shared tables, any module may write anything
- Pros: quick to build.
- Cons: nobody is responsible for the rules; direct balance updates become possible; changes in one module can silently break another.

### Option 2: One database, with each module owning its tables (chosen)
Each module is the only writer of its own tables and exposes an interface to others.
- Pros: atomic transactions across hold, capture, fee and commission; clear responsibility; supports later extraction of a module into a service.
- Cons: one database is a shared point of failure and a scaling limit.

### Option 3: A database per service
- Pros: strongest isolation.
- Cons: money movements span databases and would need sagas or compensation; much higher risk and effort for a correctness-critical system.

## Decision
Use **one SQL Server database** with **module-owned tables**. Only the owning module writes; other modules call its interface.

| Module | Owns (writes) |
|---|---|
| Accounts and Wallet | user_account, customer_profile, agent_profile, limit_policy, wallet, ledger_entry, top_up, account_block |
| Biller Catalog | biller, service, service_input_field |
| Fees and Commissions | fee_rule, fee_tier, promotion |
| Payment Processing | bill_inquiry, payment, payment_status_history, refund_request |
| Biller Integration | biller_callback, biller_query_attempt |
| Notifications | notification |
| Audit | audit_log |
| Reconciliation | settlement_file, reconciliation_item |

Rules:
1. Payment Processing never updates wallet tables; it calls `IWalletService` (hold, capture, release, credit).
2. Balances are computed from ledger entries; the `wallet` balance columns are a maintained projection updated only by the Wallet module in the same transaction as the ledger entry.
3. Concurrency on a wallet is controlled inside the Wallet module with the `version` column (optimistic concurrency), so a conflicting update is retried or rejected and a balance cannot go negative.
4. Every ledger write and admin action also writes an audit record in the same transaction.
5. Fee income and agent commission need a PayLink system wallet (owner type SYSTEM), owned by Accounts and Wallet.

## Consequences
- Positive: atomic money movements; simple concurrency control; clear ownership for review and testing.
- Negative: single database is a scaling and availability limit (covered in the architecture analysis page); ownership rules rely on discipline and review, so a pull-request checklist item is recommended.

