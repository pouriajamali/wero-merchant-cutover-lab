// Copyright (c) 2026 Pouria Jamali. SPDX-License-Identifier: MIT
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace CutoverReplay;

internal sealed record Fixture(string Name, Step[] Steps, bool IncludePayments = false);
internal sealed record Step(
    string At, string Kind, string Merchant, string? Order = null, string? Route = null,
    string? Reference = null, string? EventId = null, string? State = null,
    long? AmountMinor = null, string? Currency = null, MappingObservation[]? ObservedMappings = null,
    long? CandidateAmountMinor = null);

internal sealed record DeliveryEvidence(string EventId, string Route, string Reference, string State, string? AssertedOrder);

internal sealed record TimelineRow(
    string At, string Kind, string Merchant, string Flag, int EffectCount, string Outcome,
    string? Order = null, string? Route = null, string? Reference = null, string? NaiveLookup = null,
    Preflight? Preflight = null, MappingComparison? Comparison = null, RollbackReceipt? Rollback = null,
    DeliveryEvidence? Delivery = null);

internal sealed record Actual(IReadOnlyList<TimelineRow> Timeline, IReadOnlyList<Order> Orders, int EffectCount,
    IReadOnlyList<Payment>? Payments = null);
internal sealed record Report(string Version, string Scenario, bool Passed, JsonNode Expected, JsonNode Actual);

internal sealed class ReplayClock : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => Now;
    public DateTimeOffset Now { private get; set; }
}

internal static class Replay
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static Report Compare(Fixture fixture, JsonNode expected, string version)
    {
        var actual = JsonSerializer.SerializeToNode(Run(fixture), Json)!;
        return new Report(version, fixture.Name, JsonNode.DeepEquals(expected, actual), expected, actual);
    }

    public static Actual Run(Fixture fixture)
    {
        if (string.IsNullOrWhiteSpace(fixture.Name) || fixture.Steps is not { Length: > 0 })
            throw new ArgumentException("A fixture requires a name and at least one step.");

        var clock = new ReplayClock();
        var ledger = new Ledger(clock);
        var timeline = new List<TimelineRow>();
        DateTimeOffset? last = null;

        foreach (var step in fixture.Steps)
        {
            if (step is null)
                throw new ArgumentException("Fixture steps cannot be null.");
            if (!DateTimeOffset.TryParseExact(step.At, "yyyy-MM-dd'T'HH:mm:ss'Z'",
                    CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ||
                (last is not null && at < last))
                throw new ArgumentException("Use non-decreasing UTC timestamps in yyyy-MM-ddTHH:mm:ssZ format.");

            clock.Now = at;
            last = at;
            Ledger.RequireIdentifier(step.Merchant, "merchant");
            timeline.Add(Execute(step, ledger, fixture.IncludePayments));
        }

        return new Actual(timeline, ledger.Snapshot(), ledger.EffectCount,
            fixture.IncludePayments ? ledger.Payments : null);
    }

    private static TimelineRow Execute(Step step, Ledger ledger, bool includePayments)
    {
        Order? order = null;
        string outcome;
        string? naive = null;
        Preflight? preflight = null;
        MappingComparison? comparison = null;
        RollbackReceipt? rollback = null;
        DeliveryEvidence? delivery = null;
        switch (step.Kind)
        {
            case "create":
                var assignment = ledger.Create(step.Merchant, Need(step.Order, "order"),
                    step.AmountMinor ?? throw new ArgumentException("Missing amountMinor."),
                    Need(step.Currency, "currency"));
                order = assignment.Order;
                outcome = assignment.Created ? "assigned" : "existing";
                break;
            case "flag":
                ledger.SetFlag(step.Merchant, Routes.Require(step.Route));
                outcome = "flag-set";
                break;
            case "delivery":
                var reference = Need(step.Reference, "reference");
                var route = Routes.Require(step.Route);
                var eventId = Need(step.EventId, "eventId");
                var state = Need(step.State, "state");
                naive = ledger.NaiveLookup(step.Merchant, reference);
                (order, outcome) = ledger.Deliver(step.Merchant, route, reference, eventId, state, step.Order);
                if (includePayments)
                    delivery = new DeliveryEvidence(eventId, route, reference, state, step.Order);
                break;
            case "lookup":
                order = ledger.Lookup(step.Merchant, Need(step.Order, "order"));
                outcome = order.State;
                break;
            case "preflight":
                preflight = Rollout.Check(ledger, step.Merchant, step.ObservedMappings);
                outcome = preflight.Ready ? "ready" : "hold";
                break;
            case "dry-run":
                order = ledger.Lookup(step.Merchant, Need(step.Order, "order"));
                comparison = Rollout.Compare(ledger, order, step.CandidateAmountMinor);
                outcome = comparison.Matches ? "match" : "mismatch";
                break;
            case "rollback":
                rollback = Rollout.RestoreLegacy(ledger, step.Merchant, step.At);
                outcome = rollback.Changed ? "restored" : "already-legacy";
                break;
            default:
                throw new ArgumentException($"Unknown step kind: {step.Kind}.");
        }

        return new TimelineRow(step.At, step.Kind, step.Merchant, ledger.Flag(step.Merchant), ledger.EffectCount,
            outcome, order?.Id, order?.Route ?? step.Route, order?.Reference ?? step.Reference,
            naive, preflight, comparison, rollback, delivery);
    }

    private static string Need(string? value, string field) =>
        !string.IsNullOrWhiteSpace(value) ? value : throw new ArgumentException($"Missing {field}.");
}
