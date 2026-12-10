# Launch notes

## Article draft

**A payment rollback should not rewrite an in-flight order**

What happens if a merchant turns on a new route before an old payment finishes? In the Cutover Replay fixture, order A starts on the legacy route, order B starts after the flag flips, and A's final event is then delivered twice. A lookup through the current merchant flag misses A; the stored route and reference match both deliveries and allow one final effect. Rolling back changes only the route used by the next order. B can still be traced through its original reference.

The fixture, independent expectation and offline timeline make that failure and the recovery visible in a local .NET replay. The iDEAL-to-Wero rollout is the scenario's context. Both adapters and the event rules were designed for this synthetic lab.

The next version adds a preflight with explicit hold conditions, a no-write comparison between the two routes, and a rollback receipt that names the retained references. The fixture tests both missing mappings and route-version drift.

## Resume line

Built a merchant cutover replay that preserves in-flight payment references across a phased migration and rollback.
