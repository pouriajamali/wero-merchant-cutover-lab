# ADR 0001 — Pin the payment route on order creation

Accepted for v0.1.0.

A merchant can switch its default route while orders remain open. Looking up a final payment event through the current flag misses an older reference. Rollback recreates the same problem for orders opened during cutover.

Store the merchant, order ID, route version and provider reference at creation. Resolve a synthetic event by merchant, event route and reference. Apply a valid final state once. Track a delivery identity by merchant, route and event ID so conflicting reuses cannot mutate a different order. The final-state guard also covers redelivery with a different event ID. An order retry with the same merchant, order and amount returns the same record even when the flag changes.

The simpler comparator resolves the incoming reference under the current flag without writing. The reference fixture expects that comparator to miss A during cutover. Reconciliation and the comparator share the same input but use different lookup keys.

This is an in-memory, single-process replay. IDs, clocks, payloads and adapters are synthetic. Fixtures supply ordered UTC timestamps through an injected clock. The lab leaves durable storage, parallel coordination and provider authenticity outside the model.
