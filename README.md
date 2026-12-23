# iDEAL/Wero Cutover Replay

Maintained by [Pouria Jamali](https://github.com/pouriajamali) · [Contributing](CONTRIBUTING.md) · [Security](SECURITY.md)

A C# / .NET 10 lab for payments engineers reviewing a staged merchant migration. A merchant flag assigns routes to new orders. The replay shows why a late final payment must resolve against the order's original route and reference, even after a rollback.

![Offline rollout replay showing A paid on legacy, B open on the new route and C open on legacy, with one final effect and preflight hold and ready results.](docs/preview.webp)

## Run the rollout replay

From the source root with .NET SDK 10.0.303:

```sh
dotnet run --project src/CutoverReplay -c Release -- replay fixtures/merchant-rollout.json fixtures/merchant-rollout.expected.json
dotnet run --project src/CutoverReplay -c Release -- render fixtures/merchant-rollout.json fixtures/merchant-rollout.expected.json artifacts/rollout.html
dotnet run --project tests/CutoverReplay.Tests -c Release
```

Open `artifacts/rollout.html` locally. Use the A, B and C filters to inspect each order and expand **Expected and actual JSON** to audit the result. The [Quickstart](docs/quickstart.md) includes commands for both scenarios, prerequisites and exit codes.

## What the replay proves

| Event | Independent expectation |
| --- | --- |
| Create A, cut over the merchant, create B | A keeps `legacy-v1` / `L/orchard/A`. B takes `new-v2` / `N/orchard/B`. |
| Deliver A's final payment twice while the flag is new | A is paid once. The current-flag comparator misses the legacy reference. |
| Roll back, create C, then look up B | C takes `legacy-v1`. B is still open and traceable on `new-v2`. |

The upgrade adds preflight for each merchant. The rollout owner waits for zero open orders with missing mappings and zero route-version mismatches. The dry run displays both proposed references and compares normalized payment fields without writing. The rollback receipt identifies the open references that remain available.

| Version | Scope and evidence |
| --- | --- |
| [v0.1.0 MVP](https://github.com/pouriajamali/wero-merchant-cutover-lab/releases/tag/v0.1.0) | [Fixture](fixtures/merchant-cutover.json) · [Expected result](fixtures/merchant-cutover.expected.json) · [Routing ADR](docs/adr/0001-pin-routing.md) |
| [v0.2.0 rollout controls](https://github.com/pouriajamali/wero-merchant-cutover-lab/releases/tag/v0.2.0) | [Fixture](fixtures/merchant-rollout.json) · [Expected result](fixtures/merchant-rollout.expected.json) · [Rollout ADR](docs/adr/0002-rollout-evidence.md) |

[Tests](tests/CutoverReplay.Tests/Program.cs) · [Original concept diagram](cutover-timeline.svg) · [Case study](docs/promotion.md)

## Scope and feedback

The European Payments Initiative described a phased rollout of Wero online payments for Dutch merchants beginning 26 October 2026. The adapters, order states, event rules and data in this repo are synthetic. Each replay runs in one process with an injected UTC clock, integer minor units and no external payment connections. [EPI rollout announcement](https://epicompany.eu/media-insights/epi-company-initiates-wero-roll-out-in-the-netherlands/)

Use [Issues](https://github.com/pouriajamali/wero-merchant-cutover-lab/issues) for design suggestions, documentation or replay bugs. Include the fixture and the expected event sequence, using synthetic values. Send security reports through the private route in [SECURITY.md](SECURITY.md).

Author and maintainer · [Pouria Jamali](https://github.com/pouriajamali) · [MIT license](LICENSE)
