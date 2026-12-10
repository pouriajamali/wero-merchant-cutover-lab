# iDEAL/Wero Cutover Replay

A C# / .NET 10 lab for payments engineers reviewing a staged merchant migration. A merchant flag assigns routes to new orders. The replay shows why a late final payment must resolve against the order's original route and reference, even after a rollback.

![Offline replay output showing orders A and C on legacy, order B on the new route, and one final effect after A's duplicate delivery.](docs/preview.webp)

## Reproduce the MVP

From the source root with .NET SDK 10.0.303:

```sh
dotnet run --project src/CutoverReplay -c Release -- replay fixtures/merchant-cutover.json fixtures/merchant-cutover.expected.json
dotnet run --project src/CutoverReplay -c Release -- render fixtures/merchant-cutover.json fixtures/merchant-cutover.expected.json artifacts/cutover.html
dotnet run --project tests/CutoverReplay.Tests -c Release
```

Open `artifacts/cutover.html` locally. Use the A, B and C filters to inspect each order and expand **Expected and actual JSON** to audit the result. The [Quickstart](docs/quickstart.md) includes commands, prerequisites and exit codes.

## What the replay proves

| Event | Independent expectation |
| --- | --- |
| Create A, cut over the merchant, create B | A keeps `legacy-v1` / `L/orchard/A`. B takes `new-v2` / `N/orchard/B`. |
| Deliver A's final payment twice while the flag is new | A is paid once. The current-flag comparator misses the legacy reference. |
| Roll back, create C, then look up B | C takes `legacy-v1`. B is still open and traceable on `new-v2`. |

[v0.1.0 MVP](https://github.com/pouriajamali/wero-merchant-cutover-lab/releases/tag/v0.1.0) · [Fixture](fixtures/merchant-cutover.json) · [Expected evidence](fixtures/merchant-cutover.expected.json) · [Tests](tests/CutoverReplay.Tests/Program.cs) · [Routing ADR](docs/adr/0001-pin-routing.md) · [Original concept diagram](cutover-timeline.svg)

## Scope and feedback

The European Payments Initiative described a phased rollout of Wero online payments for Dutch merchants beginning 26 October 2026. The adapters, order states, event rules and data in this repo are synthetic. Each replay runs in one process with an injected UTC clock, integer minor units and no external payment connections. [EPI rollout announcement](https://epicompany.eu/media-insights/epi-company-initiates-wero-roll-out-in-the-netherlands/)

Use [Issues](https://github.com/pouriajamali/wero-merchant-cutover-lab/issues) for design suggestions, documentation or replay bugs. Include the fixture and the expected event sequence, using synthetic values. Send security reports through the private route in [SECURITY.md](SECURITY.md).

Author and maintainer · [Pouria Jamali](https://github.com/pouriajamali) · [MIT license](LICENSE)
