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
