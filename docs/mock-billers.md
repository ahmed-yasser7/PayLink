## Contracts (what the adapters will call)

ElectroCo v1 (JSON, pounds)
- GET  /electroco/v1/bills/{meter}      -> {meterNumber, amountDue, billRef} | 404 {errorCode: EC-404}
- POST /electroco/v1/payments           {reference, meterNumber, amount} -> {reference, status: PAID|REFUSED, transactionId, errorCode}
- GET  /electroco/v1/payments/{reference} -> same shape | 404 {status: NOT_FOUND}

AquaCo (XML, POST /aquaco/soap): GetBillRequest{CustomerCode}, SubmitPaymentRequest{CustomerCode, PaymentAmount, TxnId}, PaymentStatusRequest{TxnId}
- ResultCode: 0 ok, A-101 unknown customer, A-207 above bill, A-300 refused, A-404 unknown transaction

TopUpNet (async JSON)
- POST /topupnet/topups {reference, phoneNumber, amount, callbackUrl} -> 202 {status: ACCEPTED}
- later POST to callbackUrl {reference, status: success|failed, transactionId, reason}
- GET  /topupnet/topups/{reference} -> {status: pending|success|failed}

ElectoCo v2

- GET /electroco/v2/customers/{meterNo}/bill returns {meterNo, amountPiasters, billId}, or 404 {code: "E2-404"}
- POST /electroco/v2/transactions takes {idempotencyKey, meterNo, amountPiasters} and returns {idempotencyKey, state: SETTLED|DECLINED, txnId, code}
- GET /electroco/v2/transactions/{key} returns the same shape, or 404
- Every request carries X-Timestamp (unix seconds) and X-Signature. The signature is hex HMAC-SHA256 over METHOD\npath\ntimestamp\nbody. A bad signature gives 401 E2-401.

## Switches (PUT /admin/switches/{electroco|aquaco|topupnet}, JSON, any subset of fields)
| Field | Values | Effect |
|---|---|---|
| mode | Normal, Refuse, Timeout, TimeoutNoRecord, Down | Refuse = business refusal; Timeout = paid but slow; TimeoutNoRecord = slow and never received; Down = HTTP 503 |
| delayMs | number | Extra delay on every call |
| timeoutDelayMs | number (default 15000) | How long Timeout modes wait (biller timeout is 10 s) |
| callbackOutcome | success, failed, never | TopUpNet only |
| duplicateCallback | true/false | TopUpNet only: send the callback twice |
| callbackDelayMs | number | TopUpNet only |

Other admin calls: GET /admin/switches, POST /admin/reset, POST /admin/bills {biller, account, amount},
GET /admin/payments?biller=, POST /admin/payments {biller, reference, account, amount, status} (plant a payment),
GET /admin/settlement/{biller}?date=yyyy-MM-dd (CSV for Reconciliation).

Seed bills: electroco 1000001=350.00, 1000002=1200.50, 1000003=75.25; aquaco 2000001=120.75, 2000002=89.10.
AquaCo's natural latency is 3000 ms (appsettings `Latency`); TopUpNet's callback delay is 5000 ms (`TopUpNet:CallbackDelayMs`).
