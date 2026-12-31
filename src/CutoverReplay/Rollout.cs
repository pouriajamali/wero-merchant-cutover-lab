// Copyright (c) 2026 Pouria Jamali. SPDX-License-Identifier: MIT
namespace CutoverReplay;

internal sealed record MappingObservation(string Merchant, string Order, string Route, string Reference);
internal sealed record Preflight(
    int OpenOrders, int MissingMappings, int VersionMismatches, bool Ready,
    string[] MissingOrders, string[] VersionMismatchOrders);

internal sealed record PaymentMapping(
    string Merchant, string Order, string Route, string Reference, long AmountMinor, string Currency);
internal sealed record MappingComparison(
    PaymentMapping Legacy, PaymentMapping New, bool Matches, string[] Differences, int EffectsAdded);
internal sealed record RollbackReceipt(
    string At, string Merchant, string FromRoute, string ToRoute, bool Changed,
    MappingObservation[] RetainedOpenMappings, int EffectsAdded);

internal static class Rollout
{
    public static Preflight Check(Ledger ledger, string merchant, MappingObservation[]? observations)
    {
        Ledger.RequireIdentifier(merchant, "merchant");
        var observed = new Dictionary<string, MappingObservation>(StringComparer.Ordinal);
        foreach (var mapping in observations ?? ledger.ReadMappings())
        {
            if (mapping is null)
                throw new ArgumentException("Mapping observations cannot be null.");
            if (mapping.Merchant != merchant)
                continue;
            Ledger.RequireIdentifier(mapping.Order, "observed order");
            if (string.IsNullOrWhiteSpace(mapping.Reference) || string.IsNullOrWhiteSpace(mapping.Route))
                throw new ArgumentException("Mapping observations require a route and reference.");
            if (!observed.TryAdd(mapping.Order, mapping))
                throw new ArgumentException($"Multiple mapping observations for {merchant}/{mapping.Order}.");
        }

        var open = OpenOrders(ledger, merchant);
        var missing = new List<string>();
        var mismatched = new List<string>();
        foreach (var order in open)
        {
            if (!observed.TryGetValue(order.Id, out var mapping) || mapping.Reference != order.Reference)
                missing.Add(order.Id);
            else if (mapping.Route != order.Route)
                mismatched.Add(order.Id);
        }

        return new Preflight(open.Length, missing.Count, mismatched.Count,
            missing.Count == 0 && mismatched.Count == 0, missing.ToArray(), mismatched.ToArray());
    }

    public static MappingComparison Compare(Ledger ledger, Order order, long? candidateAmountMinor)
    {
        if (candidateAmountMinor is <= 0)
            throw new ArgumentException("A dry-run candidate amount must be positive.");

        var before = ledger.EffectCount;
        var legacy = ledger.Project(Routes.Legacy, order, order.AmountMinor);
        var next = ledger.Project(Routes.New, order, candidateAmountMinor ?? order.AmountMinor);
        var differences = new List<string>();
        if (legacy.Merchant != next.Merchant)
            differences.Add("merchant");
        if (legacy.Order != next.Order)
            differences.Add("order");
        if (legacy.AmountMinor != next.AmountMinor)
            differences.Add("amountMinor");
        if (legacy.Currency != next.Currency)
            differences.Add("currency");

        return new MappingComparison(legacy, next, differences.Count == 0, differences.ToArray(),
            ledger.EffectCount - before);
    }

    public static RollbackReceipt RestoreLegacy(Ledger ledger, string merchant, string at)
    {
        var from = ledger.Flag(merchant);
        var open = OpenOrders(ledger, merchant);
        var before = ledger.EffectCount;
        ledger.SetFlag(merchant, Routes.Legacy);
        var mappingsAfter = ledger.ReadMappings().ToHashSet();
        var retained = open
            .Select(order => new MappingObservation(order.Merchant, order.Id, order.Route, order.Reference))
            .Where(mappingsAfter.Contains)
            .ToArray();

        return new RollbackReceipt(at, merchant, from, ledger.Flag(merchant), from != Routes.Legacy,
            retained, ledger.EffectCount - before);
    }

    private static Order[] OpenOrders(Ledger ledger, string merchant) =>
        ledger.Snapshot().Where(order => order.Merchant == merchant && (order.State is "open" or "unknown")).ToArray();
}
