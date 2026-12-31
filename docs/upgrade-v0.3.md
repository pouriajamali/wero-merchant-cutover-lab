# Upgrade to v0.3.0

Build with .NET SDK 10.0.303 as before. Both v0.2.0 fixtures and their expected JSON remain usable. The `replay` and `render` commands and their exit codes are unchanged.

Set `"includePayments": true` at the fixture root to get `actual.payments` and delivery details in the timeline. Update the corresponding expected JSON when opting in. Each payment row records the merchant, original order ID, pinned route and reference, amount in integer minor units, currency, accepted event ID and UTC payment time. Rows are in the order in which payment was confirmed. `effectCount` keeps its existing meaning and counts terminal transitions, including failures.

## Replay rules

- A delivery resolves by merchant, route version and reference. When the input includes `order`, the asserted order must agree with the mapping. A mismatch returns `reference-conflict` before reserving the delivery key. Unmapped references return `unmatched`.
- The delivery key is merchant, route version and event ID. Identical repeats return `duplicate`. Reuse with a different reference or state returns `delivery-conflict`. Event IDs can repeat on another route without sharing state.
- An `unknown` observation reserves the event key and leaves the order unresolved and eligible for preflight and rollback receipts. A later `paid` or `failed` event for the same pinned reference uses a new event ID.
- The first terminal result is retained. A repeat under a new ID returns `already-final`, and an inconsistent later state returns `state-conflict`. Only the first `paid` transition writes a payment row. A terminal failure remains visible in `orders` and in the timeline.
- Each rollback sends future orders back to the legacy route. Previously assigned orders keep their original route and reference across both round trips.

The [round-trip fixture](../fixtures/merchant-round-trips.json) demonstrates two rollbacks and 25 ordered events. The [separate expectation](../fixtures/merchant-round-trips.expected.json) records three paid orders, one terminal failure and one unresolved order. Apply these rules only to the synthetic lab. The replay holds state in memory and processes inputs sequentially.
