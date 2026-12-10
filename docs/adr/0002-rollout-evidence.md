# ADR 0002 — Audit rollout and restore the default explicitly

Accepted for v0.2.0. [ADR 0001](0001-pin-routing.md) still defines payment reconciliation.

A flag change is easy to reverse. An untraceable order is harder to recover. The preflight compares the merchant's open orders with an observed reference index. A missing row or wrong reference counts as missing. A row with the correct reference and a different route version counts as a version mismatch. Hold if either count is nonzero. The fixture shows two supplied fault snapshots and then uses the real in-memory index for the clean measure. Duplicate observation rows for one order are ambiguous and fail validation. The preflight is advisory and does not modify flags or orders.

The dry run projects a single order through both synthetic adapters and compares merchant, order, amount in minor units and currency. Route versions and generated references are displayed as route-specific evidence. A fixture can supply a divergent new-route amount to exercise a mismatch. The comparison neither writes a mapping nor delivers a payment event. The report records the actual effect-count delta.

Rollback restores the merchant's legacy flag and emits a UTC receipt with the previous flag, new flag and open mappings still present after the change. It preserves the route chosen by any open order. Repeating rollback with a legacy flag yields an unchanged receipt and adds zero effects. Receipts are replay evidence held in memory with one invocation.
