// Copyright (c) 2026 Pouria Jamali. SPDX-License-Identifier: MIT
namespace CutoverReplay;

internal static class Routes
{
    public const string Legacy = "legacy-v1";
    public const string New = "new-v2";

    public static string Require(string? version) => version switch
    {
        Legacy => Legacy,
        New => New,
        _ => throw new ArgumentException("Expected route legacy-v1 or new-v2.")
    };
}

internal interface ISyntheticAdapter
{
    string CreateReference(string merchant, string order);
}

internal sealed class LegacyAdapter : ISyntheticAdapter
{
    public string CreateReference(string merchant, string order) => $"L/{merchant}/{order}";
}

internal sealed class NewAdapter : ISyntheticAdapter
{
    public string CreateReference(string merchant, string order) => $"N/{merchant}/{order}";
}

internal sealed record Order(
    string Merchant, string Id, string Route, string Reference,
    long AmountMinor, string Currency, DateTimeOffset CreatedAt, string State = "open");

internal sealed record Delivery(string Reference, string State);
internal sealed record Payment(
    string Merchant, string Order, string Route, string Reference, long AmountMinor,
    string Currency, string EventId, DateTimeOffset PaidAt);

internal sealed class Ledger
{
    private readonly TimeProvider clock;
    private readonly Dictionary<string, string> flags = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ISyntheticAdapter> adapters = new(StringComparer.Ordinal)
    {
        [Routes.Legacy] = new LegacyAdapter(),
        [Routes.New] = new NewAdapter()
    };
    private readonly Dictionary<(string Merchant, string Id), Order> orders = [];
    private readonly Dictionary<(string Merchant, string Route, string Reference), string> index = [];
    private readonly Dictionary<(string Merchant, string Route, string Id), Delivery> deliveries = [];
    private readonly List<Payment> payments = [];

    public Ledger(TimeProvider clock) => this.clock = clock;

    public int EffectCount { get; private set; }
    public IReadOnlyList<Payment> Payments => payments.AsReadOnly();

    public IReadOnlyList<Order> Snapshot() => orders.Values
        .OrderBy(order => order.Merchant, StringComparer.Ordinal)
        .ThenBy(order => order.Id, StringComparer.Ordinal)
        .ToArray();

    public string Flag(string merchant) => flags.GetValueOrDefault(merchant, Routes.Legacy);

    public void SetFlag(string merchant, string route)
    {
        RequireIdentifier(merchant, "merchant");
        flags[merchant] = Routes.Require(route);
    }

    public (Order Order, bool Created) Create(string merchant, string id, long amountMinor, string currency)
    {
        RequireIdentifier(merchant, "merchant");
        RequireIdentifier(id, "order");
        if (amountMinor <= 0 || currency is not { Length: 3 } || currency.Any(c => c is < 'A' or > 'Z'))
            throw new ArgumentException("Orders require a positive integer amountMinor and a three-letter uppercase currency.");

        if (orders.TryGetValue((merchant, id), out var previous))
        {
            if (previous.AmountMinor != amountMinor || previous.Currency != currency)
                throw new InvalidOperationException("Order ID already has different payment terms.");
            return (previous, false);
        }

        var route = Flag(merchant);
        var reference = adapters[route].CreateReference(merchant, id);
        var order = new Order(merchant, id, route, reference, amountMinor, currency, clock.GetUtcNow());
        index.Add((merchant, route, reference), id);
        orders.Add((merchant, id), order);
        return (order, true);
    }

    public Order Lookup(string merchant, string id) =>
        orders.TryGetValue((merchant, id), out var order)
            ? order
            : throw new ArgumentException($"Order {id} does not exist for {merchant}.");

    public string NaiveLookup(string merchant, string reference) =>
        index.ContainsKey((merchant, Flag(merchant), reference)) ? "matched" : "unmatched";

    public MappingObservation[] ReadMappings() => index.Select(pair =>
        new MappingObservation(pair.Key.Merchant, pair.Value, pair.Key.Route, pair.Key.Reference)).ToArray();

    public PaymentMapping Project(string route, Order order, long amountMinor) =>
        new(order.Merchant, order.Id, route, adapters[route].CreateReference(order.Merchant, order.Id),
            amountMinor, order.Currency);

    public (Order? Order, string Outcome) Deliver(
        string merchant, string route, string reference, string eventId, string state, string? assertedOrder = null)
    {
        RequireIdentifier(merchant, "merchant");
        RequireIdentifier(eventId, "eventId");
        Routes.Require(route);
        if (state is not ("paid" or "failed" or "unknown"))
            throw new ArgumentException("A delivery state must be paid, failed, or unknown.");
        if (assertedOrder is not null)
            RequireIdentifier(assertedOrder, "delivery order");

        if (!index.TryGetValue((merchant, route, reference), out var id))
            return (null, "unmatched");

        var order = Lookup(merchant, id);
        if (assertedOrder is not null && assertedOrder != order.Id)
            return (order, "reference-conflict");

        var key = (merchant, route, eventId);
        var delivery = new Delivery(reference, state);
        if (deliveries.TryGetValue(key, out var previous))
            return (order, previous == delivery ? "duplicate" : "delivery-conflict");

        // A consistently mapped delivery owns its ID even when the order is already final.
        deliveries.Add(key, delivery);
        if (order.State is "paid" or "failed")
            return (order, order.State == state ? "already-final" : "state-conflict");

        order = order with { State = state };
        orders[(merchant, id)] = order;
        if (state == "unknown")
            return (order, "unknown");

        EffectCount++;
        if (state == "paid")
            payments.Add(new Payment(merchant, order.Id, order.Route, order.Reference,
                order.AmountMinor, order.Currency, eventId, clock.GetUtcNow()));
        return (order, "applied");
    }

    public static void RequireIdentifier(string? value, string field)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 48 ||
            value.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('-' or '_')))
            throw new ArgumentException($"Invalid {field} identifier.");
    }
}
