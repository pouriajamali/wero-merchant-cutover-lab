# iDEAL/Wero Cutover Replay

Maintained by [Pouria Jamali](https://github.com/pouriajamali) · [Contributing](CONTRIBUTING.md) · [Security](SECURITY.md)

A C# / .NET 10 lab for payments engineers reviewing a staged merchant migration. A merchant flag assigns routes to new orders. The replay shows why a late final payment must resolve against the order's original route and reference, even after a rollback.

The v0.3.0 replay combines two cutovers and rollbacks with late deliveries from both routes.

```mermaid
flowchart LR
  A["Legacy · A opens"] --> B["New · B opens"] --> C["Rollback 1 · C opens"]
  C --> D["New again · D opens"] --> E["Rollback 2 · E opens"]
  B -. "A pays on legacy" .-> C
  C -. "B pays on new" .-> D
  E --> P["D pays on new"]
```

## Run the round-trip replay

With .NET SDK 10.0.303, run these commands from the source root.

```sh
dotnet run --project src/CutoverReplay -c Release -- replay fixtures/merchant-round-trips.json fixtures/merchant-round-trips.expected.json
dotnet run --project src/CutoverReplay -c Release -- render fixtures/merchant-round-trips.json fixtures/merchant-round-trips.expected.json artifacts/round-trips.html
dotnet run --project tests/CutoverReplay.Tests -c Release
```

Open `artifacts/round-trips.html` locally. Inspect **Recorded payments**, filter deliveries by order, and expand **Expected and actual JSON** to audit the result. See the [Quickstart](docs/quickstart.md) and [upgrade guide](docs/upgrade-v0.3.md).

## What the replay proves

| Event | Independent expectation |
| --- | --- |
| Deliver A during cutover and B and D after their respective rollbacks | A pays once on `L/orchard/A`, B once on `N/orchard/B`, and D once on `N/orchard/D`. |
| Repeat deliveries or submit contradictory states and references | Exact duplicates, key reuse and inconsistent reference claims add no payment rows. |
| Resolve C as failed and leave E unknown | C remains failed on `L/orchard/C`. E remains unresolved on `L/orchard/E`. Both appear in the order report. |

Preflight, dry-run comparison and rollback receipts remain available. Preflight and rollback receipts treat unknown orders as unresolved.

| Version | Scope and evidence |
| --- | --- |
| [v0.1.0 MVP](https://github.com/pouriajamali/wero-merchant-cutover-lab/releases/tag/v0.1.0) | [Fixture](fixtures/merchant-cutover.json) · [Expected result](fixtures/merchant-cutover.expected.json) · [Routing ADR](docs/adr/0001-pin-routing.md) |
| [v0.2.0 rollout controls](https://github.com/pouriajamali/wero-merchant-cutover-lab/releases/tag/v0.2.0) | [Fixture](fixtures/merchant-rollout.json) · [Expected result](fixtures/merchant-rollout.expected.json) · [Rollout ADR](docs/adr/0002-rollout-evidence.md) |
| [v0.3.0 repeated cutovers](https://github.com/pouriajamali/wero-merchant-cutover-lab/releases/tag/v0.3.0) | [Fixture](fixtures/merchant-round-trips.json) · [Expected result](fixtures/merchant-round-trips.expected.json) · [Offline demo](https://github.com/pouriajamali/wero-merchant-cutover-lab/releases/download/v0.3.0/wero-v0.3.0-demo.html) |

[Tests](tests/CutoverReplay.Tests/Program.cs) · [Original concept diagram](cutover-timeline.svg) · [Case study](docs/promotion.md)

## Scope and feedback

The European Payments Initiative described a phased rollout of Wero online payments for Dutch merchants beginning 26 October 2026. The adapters, order states, event rules and data in this repo are synthetic. Each replay runs in one process with an injected UTC clock, integer minor units and no external payment connections. [EPI rollout announcement](https://epicompany.eu/media-insights/epi-company-initiates-wero-roll-out-in-the-netherlands/)

Use [Issues](https://github.com/pouriajamali/wero-merchant-cutover-lab/issues) for design suggestions, documentation or replay bugs. Include the fixture and the expected event sequence, using synthetic values. Send security reports through the private route in [SECURITY.md](SECURITY.md).

Author and maintainer · [Pouria Jamali](https://github.com/pouriajamali) · [MIT license](LICENSE)
