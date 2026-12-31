// Copyright (c) 2026 Pouria Jamali. SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;
using CutoverReplay;
using Cli = CutoverReplay.Program;

var cases = new (string Name, Action Check)[]
{
    ("Golden cutover fixture and independently authored expected evidence", Golden),
    ("Changing a merchant flag leaves other merchants and existing orders alone", MerchantIsolation),
    ("Late delivery and retry apply one final effect", Idempotency),
    ("Mismatched merchant and version cannot resolve an old reference", Scope),
    ("Conflicting replay and different-event terminal conflict keep the first result", Conflicts),
    ("Order retry after cutover preserves original mapping and UTC timestamp", OrderRetry),
    ("Reject invalid amount, currency and clock order", Validation),
    ("CLI distinguishes pass, discrepancy and invalid input; HTML embeds JSON", CliContract),
    ("Golden rollout fixture independently asserts hold, dry-run and rollback", RolloutGolden),
    ("Preflight keeps merchant scope and separates missing from version mismatches", RolloutPreflight),
    ("Dry-run never allocates orders or payment effects", RolloutComparison),
    ("Rollback receipt preserves open references and repeated rollback adds no effects", RolloutRollback),
    ("Two round trips match the independent timeline and unique final payment rows", RoundTrips),
    ("A conflicting order claim leaves the right reference and event key usable", ReferenceConflict),
    ("Unknown stays unresolved, reserves the delivery key and can settle under a new key", UnknownDelivery),
    ("Final failure and payment are immutable, but only payment enters the report", PaymentRows)
};
var failed = 0;
foreach (var (name, check) in cases)
{
    try
    {
        check();
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception error)
    {
        failed++;
        Console.Error.WriteLine($"FAIL {name}: {error.Message}");
    }
}
Console.WriteLine($"{cases.Length - failed}/{cases.Length} passed");
return failed == 0 ? 0 : 1;

static void Golden()
{
    using var output = new StringWriter();
    using var errors = new StringWriter();
    Equal(0, Cli.Run(["replay", "fixtures/merchant-cutover.json", "fixtures/merchant-cutover.expected.json"], output, errors),
        errors.ToString());
    var report = JsonNode.Parse(output.ToString())!;
    Equal(1, (int)report["actual"]!["effectCount"]!);
    Equal("unmatched", (string?)report["actual"]!["timeline"]![3]!["naiveLookup"]);
    Equal("open", (string?)report["actual"]!["orders"]![1]!["state"]);
}

static void MerchantIsolation()
{
    var ledger = NewLedger();
    var first = ledger.Create("shop1", "A", 990, "EUR").Order;
    ledger.SetFlag("shop1", Routes.New);
    Equal(Routes.Legacy, first.Route);
    Equal(Routes.New, ledger.Create("shop1", "B", 990, "EUR").Order.Route);
    Equal(Routes.Legacy, ledger.Create("shop2", "A", 990, "EUR").Order.Route);
}

static void Idempotency()
{
    var ledger = NewLedger();
    var order = ledger.Create("shop", "A", 990, "EUR").Order;
    ledger.SetFlag("shop", Routes.New);
    Equal("applied", ledger.Deliver("shop", order.Route, order.Reference, "E", "paid").Outcome);
    Equal("duplicate", ledger.Deliver("shop", order.Route, order.Reference, "E", "paid").Outcome);
    Equal("already-final", ledger.Deliver("shop", order.Route, order.Reference, "E2", "paid").Outcome);
    Equal(1, ledger.EffectCount);
}

static void Scope()
{
    var ledger = NewLedger();
    var order = ledger.Create("shop1", "A", 990, "EUR").Order;
    Equal("unmatched", ledger.Deliver("shop2", order.Route, order.Reference, "E", "paid").Outcome);
    Equal("unmatched", ledger.Deliver("shop1", Routes.New, order.Reference, "E", "paid").Outcome);
    Equal("applied", ledger.Deliver("shop1", order.Route, order.Reference, "E", "paid").Outcome);
}

static void Conflicts()
{
    var ledger = NewLedger();
    var a = ledger.Create("shop", "A", 990, "EUR").Order;
    var b = ledger.Create("shop", "B", 990, "EUR").Order;
    Equal("applied", ledger.Deliver("shop", a.Route, a.Reference, "E", "paid").Outcome);
    Equal("delivery-conflict", ledger.Deliver("shop", a.Route, a.Reference, "E", "failed").Outcome);
    Equal("delivery-conflict", ledger.Deliver("shop", b.Route, b.Reference, "E", "paid").Outcome);
    Equal("state-conflict", ledger.Deliver("shop", a.Route, a.Reference, "E2", "failed").Outcome);
    Equal("delivery-conflict", ledger.Deliver("shop", b.Route, b.Reference, "E2", "paid").Outcome);
    Equal("already-final", ledger.Deliver("shop", a.Route, a.Reference, "E3", "paid").Outcome);
    Equal("delivery-conflict", ledger.Deliver("shop", b.Route, b.Reference, "E3", "paid").Outcome);
    Equal("paid", ledger.Lookup("shop", "A").State);
    Equal("open", ledger.Lookup("shop", "B").State);
    Equal(1, ledger.EffectCount);
}

static void OrderRetry()
{
    var clock = new ReplayClock { Now = DateTimeOffset.UnixEpoch };
    var ledger = new Ledger(clock);
    var assignment = ledger.Create("shop", "A", 990, "EUR");
    var order = assignment.Order;
    Equal(true, assignment.Created);
    clock.Now = DateTimeOffset.UnixEpoch.AddSeconds(1);
    ledger.SetFlag("shop", Routes.New);
    var retry = ledger.Create("shop", "A", 990, "EUR");
    Equal(order, retry.Order);
    Equal(false, retry.Created);
    Equal(DateTimeOffset.UnixEpoch, order.CreatedAt);
    Throws<InvalidOperationException>(() => ledger.Create("shop", "A", 991, "EUR"));

    const string t = "2026-11-02T09:00:00Z";
    var replay = Replay.Run(new Fixture("order retry",
    [
        new(t, "create", "shop", "A", AmountMinor: 990, Currency: "EUR"),
        new(t, "flag", "shop", Route: Routes.New),
        new(t, "create", "shop", "A", AmountMinor: 990, Currency: "EUR")
    ]));
    Equal("existing", replay.Timeline[2].Outcome);
    Equal(Routes.New, replay.Timeline[2].Flag);
    Equal("L/shop/A", replay.Timeline[2].Reference);
}

static void Validation()
{
    var ledger = NewLedger();
    Throws<ArgumentException>(() => ledger.Create("shop", "A", 0, "EUR"));
    Throws<ArgumentException>(() => ledger.Create("shop", "A", 1, "eur"));
    Throws<ArgumentException>(() => ledger.Create("shop", "A/1", 1, "EUR"));
    Throws<ArgumentException>(() => Replay.Run(new Fixture("bad order",
    [
        new("2026-11-02T09:02:00Z", "flag", "shop", Route: Routes.New),
        new("2026-11-02T09:01:00Z", "flag", "shop", Route: Routes.Legacy)
    ])));
    Throws<ArgumentException>(() => Replay.Run(new Fixture("bad offset",
    [
        new("2026-11-02T09:02:00+01:00", "flag", "shop", Route: Routes.New)
    ])));
    Equal(0, ledger.Snapshot().Count);
}

static void CliContract()
{
    var directory = Path.Combine("artifacts", "tests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(directory);
    try
    {
        using var output = new StringWriter();
        using var errors = new StringWriter();
        var bad = Path.Combine(directory, "bad.expected.json");
        var html = Path.Combine(directory, "index.html");
        File.WriteAllText(bad, "{\"effectCount\": 999}");
        Equal(1, Cli.Run(["replay", "fixtures/merchant-cutover.json", bad], output, errors));
        Equal(false, (bool)JsonNode.Parse(output.ToString())!["passed"]!);
        Equal(2, Cli.Run(["replay", "fixtures/missing.json", bad], output, errors));
        Equal(2, Cli.Run(["render", "fixtures/merchant-cutover.json", bad, Path.Combine(directory, "invalid.json")], output, errors));
        Equal(0, Cli.Run(["render", "fixtures/merchant-cutover.json", "fixtures/merchant-cutover.expected.json", html], output, errors));
        var page = File.ReadAllText(html);
        Equal(true, page.Contains("id=\"replay-data\">{", StringComparison.Ordinal));
        Equal(true, page.Contains("\"effectCount\": 1", StringComparison.Ordinal));
        Equal(false, page.Contains("{{REPLAY_JSON}}", StringComparison.Ordinal));
    }
    finally
    {
        Directory.Delete(directory, recursive: true);
    }
}

static Ledger NewLedger() => new(new ReplayClock { Now = DateTimeOffset.UnixEpoch });

static void RolloutGolden()
{
    using var output = new StringWriter();
    using var errors = new StringWriter();
    Equal(0, Cli.Run(["replay", "fixtures/merchant-rollout.json", "fixtures/merchant-rollout.expected.json"], output, errors),
        errors.ToString());
    var actual = JsonNode.Parse(output.ToString())!["actual"]!;
    var timeline = actual["timeline"]!;
    Equal(1, (int)timeline[1]!["preflight"]!["missingMappings"]!);
    Equal(1, (int)timeline[2]!["preflight"]!["versionMismatches"]!);
    Equal(0, (int)timeline[5]!["comparison"]!["effectsAdded"]!);
    Equal("N/orchard/B", (string?)timeline[10]!["rollback"]!["retainedOpenMappings"]![0]!["reference"]);
    Equal(1, (int)actual["effectCount"]!);
}

static void RolloutPreflight()
{
    var ledger = NewLedger();
    var a = ledger.Create("shop1", "A", 990, "EUR").Order;
    var b = ledger.Create("shop1", "B", 990, "EUR").Order;
    var c = ledger.Create("shop1", "C", 990, "EUR").Order;
    ledger.Create("shop2", "A", 990, "EUR");
    ledger.Deliver("shop1", c.Route, c.Reference, "E", "paid");
    var observed = new MappingObservation[]
    {
        new("shop2", "A", a.Route, a.Reference),
        new("shop1", "A", a.Route, "wrong-reference"),
        new("shop1", "B", Routes.New, b.Reference),
        new("shop1", "C", Routes.New, c.Reference)
    };
    var result = Rollout.Check(ledger, "shop1", observed);
    Equal(2, result.OpenOrders);
    Equal("A", result.MissingOrders.Single());
    Equal("B", result.VersionMismatchOrders.Single());
    Equal(false, result.Ready);
    Equal(true, Rollout.Check(ledger, "shop2", null).Ready);
    Equal(true, Rollout.Check(ledger, "shop1", null).Ready);
    Equal(true, Rollout.Check(ledger, "unused", []).Ready);
    Throws<ArgumentException>(() => Rollout.Check(ledger, "shop1",
        [new("shop1", "A", a.Route, a.Reference), new("shop1", "A", Routes.New, a.Reference)]));
}

static void RolloutComparison()
{
    var ledger = NewLedger();
    var a = ledger.Create("shop", "A", 990, "EUR").Order;
    var same = Rollout.Compare(ledger, a, null);
    Equal(true, same.Matches);
    Equal("L/shop/A", same.Legacy.Reference);
    Equal("N/shop/A", same.New.Reference);
    var changed = Rollout.Compare(ledger, a, 991);
    Equal("amountMinor", changed.Differences.Single());
    Equal(0, changed.EffectsAdded);
    Equal(a, ledger.Snapshot().Single());
    Equal(a.Reference, ledger.ReadMappings().Single().Reference);
    Equal("unmatched", ledger.Deliver("shop", Routes.New, same.New.Reference, "E", "paid").Outcome);
    Equal(0, ledger.EffectCount);
}

static void RolloutRollback()
{
    var ledger = NewLedger();
    ledger.SetFlag("shop", Routes.New);
    ledger.SetFlag("other", Routes.New);
    var b = ledger.Create("shop", "B", 990, "EUR").Order;
    var receipt = Rollout.RestoreLegacy(ledger, "shop", "2026-11-02T09:05:00Z");
    Equal(true, receipt.Changed);
    Equal(Routes.New, receipt.FromRoute);
    Equal(Routes.Legacy, receipt.ToRoute);
    Equal(b.Reference, receipt.RetainedOpenMappings.Single().Reference);
    Equal(Routes.Legacy, ledger.Create("shop", "C", 990, "EUR").Order.Route);
    Equal(Routes.New, ledger.Flag("other"));
    Equal(false, Rollout.RestoreLegacy(ledger, "shop", receipt.At).Changed);
    Equal(0, receipt.EffectsAdded);
    Equal("applied", ledger.Deliver("shop", b.Route, b.Reference, "E", "paid").Outcome);
}

static void RoundTrips()
{
    using var output = new StringWriter();
    using var errors = new StringWriter();
    Equal(0, Cli.Run(["replay", "fixtures/merchant-round-trips.json", "fixtures/merchant-round-trips.expected.json"],
        output, errors), errors.ToString());
    var actual = JsonNode.Parse(output.ToString())!["actual"]!;
    var rows = actual["payments"]!.AsArray();
    Equal("A,B,D", string.Join(",", rows.Select(row => (string?)row!["order"])));
    Equal("L/orchard/A,N/orchard/B,N/orchard/D", string.Join(",", rows.Select(row => (string?)row!["reference"])));
    Equal("failed", (string?)actual["orders"]![2]!["state"]);
    Equal("unknown", (string?)actual["orders"]![4]!["state"]);
    Equal(4, (int)actual["effectCount"]!);
}

static void ReferenceConflict()
{
    var ledger = NewLedger();
    var a = ledger.Create("shop", "A", 1, "EUR").Order;
    var b = ledger.Create("shop", "B", 2, "EUR").Order;
    Equal("reference-conflict", ledger.Deliver("shop", a.Route, a.Reference, "E", "paid", "B").Outcome);
    Equal("unmatched", ledger.Deliver("shop", Routes.New, b.Reference, "E", "paid", "B").Outcome);
    Equal("open", ledger.Lookup("shop", "A").State);
    Equal("open", ledger.Lookup("shop", "B").State);
    Equal(0, ledger.Payments.Count);
    Equal("applied", ledger.Deliver("shop", b.Route, b.Reference, "E", "paid", "B").Outcome);
    Equal("delivery-conflict", ledger.Deliver("shop", a.Route, a.Reference, "E", "paid", "A").Outcome);
    Equal("open", ledger.Lookup("shop", "A").State);
    Equal(b.Reference, ledger.Payments.Single().Reference);
}

static void UnknownDelivery()
{
    var ledger = NewLedger();
    ledger.SetFlag("shop", Routes.New);
    var b = ledger.Create("shop", "B", 420, "EUR").Order;
    Equal("unknown", ledger.Deliver("shop", b.Route, b.Reference, "E", "unknown").Outcome);
    Equal(1, Rollout.Check(ledger, "shop", []).MissingMappings);
    Equal(b.Reference, Rollout.RestoreLegacy(ledger, "shop", "2026-11-03T09:00:00Z")
        .RetainedOpenMappings.Single().Reference);
    Equal("duplicate", ledger.Deliver("shop", b.Route, b.Reference, "E", "unknown").Outcome);
    Equal("delivery-conflict", ledger.Deliver("shop", b.Route, b.Reference, "E", "paid").Outcome);
    Equal("unknown", ledger.Lookup("shop", "B").State);
    Equal(0, ledger.EffectCount);
    Equal(0, ledger.Payments.Count);
    Equal("applied", ledger.Deliver("shop", b.Route, b.Reference, "E2", "paid").Outcome);
    Equal("state-conflict", ledger.Deliver("shop", b.Route, b.Reference, "E3", "unknown").Outcome);
    Equal("paid", ledger.Lookup("shop", "B").State);
    Equal(1, ledger.Payments.Count);
}

static void PaymentRows()
{
    var ledger = NewLedger();
    var a = ledger.Create("shop", "A", long.MaxValue, "EUR").Order;
    var b = ledger.Create("shop", "B", 1, "EUR").Order;
    Throws<ArgumentException>(() => ledger.Deliver("shop", a.Route, a.Reference, "A1", "pending"));
    Equal("applied", ledger.Deliver("shop", a.Route, a.Reference, "A1", "paid").Outcome);
    Equal("already-final", ledger.Deliver("shop", a.Route, a.Reference, "A2", "paid").Outcome);
    Equal("applied", ledger.Deliver("shop", b.Route, b.Reference, "B1", "failed").Outcome);
    Equal("state-conflict", ledger.Deliver("shop", b.Route, b.Reference, "B2", "paid").Outcome);
    Equal(2, ledger.EffectCount);
    Equal(new Payment("shop", "A", a.Route, a.Reference, long.MaxValue, "EUR", "A1", DateTimeOffset.UnixEpoch),
        ledger.Payments.Single());
}

static void Throws<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new Exception($"Expected {typeof(T).Name}.");
}

static void Equal<T>(T expected, T actual, string? details = null)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new Exception($"Expected {expected}, got {actual}. {details}");
}
