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
    ("CLI distinguishes pass, discrepancy and invalid input; HTML embeds JSON", CliContract)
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
