# Quickstart

From the repository root or an extracted release source ZIP, use .NET SDK 10.0.303. No package feeds are needed. These commands work in PowerShell or a POSIX shell.

```sh
dotnet --version
dotnet build src/CutoverReplay -c Release
dotnet run --project src/CutoverReplay -c Release --no-build -- replay fixtures/merchant-cutover.json fixtures/merchant-cutover.expected.json
dotnet run --project src/CutoverReplay -c Release --no-build -- render fixtures/merchant-cutover.json fixtures/merchant-cutover.expected.json artifacts/cutover.html
dotnet run --project tests/CutoverReplay.Tests -c Release
```

The replay writes JSON with the separate hand-authored `expected` and computed `actual` objects. Exit codes are **0** for equality, **1** for differing evidence and **2** for invalid input or an I/O error. Output errors use stderr. The test runner exits **1** on a failing check and **0** when all pass.

Open `artifacts/cutover.html` as a local file in a browser. Select an order to filter the timeline and expand **Expected and actual JSON** to see the comparison. The page embeds the exact result from the replay and uses no network calls.

The example creates A on `legacy-v1`, flips the merchant to `new-v2` and creates B. A's late final delivery and its duplicate leave one effect and one paid order. After rollback C takes `legacy-v1` and B remains open under `new-v2`. The current-flag comparator misses A's old reference during cutover.

## Rollout controls in v0.2.0

```sh
dotnet run --project src/CutoverReplay -c Release --no-build -- replay fixtures/merchant-rollout.json fixtures/merchant-rollout.expected.json
dotnet run --project src/CutoverReplay -c Release --no-build -- render fixtures/merchant-rollout.json fixtures/merchant-rollout.expected.json artifacts/rollout.html
```

Open `artifacts/rollout.html` to see the preflight indicators, dry-run comparisons and rollback receipt. The two supplied audit snapshots show one missing mapping and one version mismatch respectively. Each gives an advisory `hold`. This check never changes the flag or automatically blocks a later flag step. The clean snapshot shows zero for both indicators. The second dry run injects a one-minor-unit change in the new-route amount. Each dry run adds zero effects, as does rollback. The receipt records B's original reference.

The rollout owner checks both counters before changing the flag, waits for both to reach zero and retains the clean comparison and any rollback receipt.

## Repeated cutovers in v0.3.0

```sh
dotnet run --project src/CutoverReplay -c Release --no-build -- replay fixtures/merchant-round-trips.json fixtures/merchant-round-trips.expected.json
dotnet run --project src/CutoverReplay -c Release --no-build -- render fixtures/merchant-round-trips.json fixtures/merchant-round-trips.expected.json artifacts/round-trips.html
```

Open `artifacts/round-trips.html` locally. The independent expected report contains three payment rows, for A, B and D, and four terminal transitions, including C's failure. E stays unknown. The order panel shows the original reference for each order. The timeline shows the received reference and the pinned match separately on deliveries. See the [upgrade guide](upgrade-v0.3.md) for the JSON fields and delivery rules.
