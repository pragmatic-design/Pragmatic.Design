using Pragmatic.Internationalization.Context;
using Pragmatic.Internationalization.Types;
using Pragmatic.MultiTenancy;
using Pragmatic.Persistence.Query;
using Pragmatic.Persistence.Query.Filters;
using Pragmatic.Persistence.Sql;
using Xunit;

namespace PragmaticEntities.Tests;

/// <summary>
///     <c>[Sort(ByLabel = true)]</c> and <c>[Filter(ByLabel = true)]</c> on the five databases (#1134): the rows ordered and matched by the label of
///     their option in the caller's language, not by the key the row holds. An enum's label is a CASE of its values; a lookup's is a subquery on its
///     table, its <c>LocalizedString</c> read in the caller's culture, then its language, then <c>en</c>, each written into the statement.
/// </summary>
[Collection("pragmatic databases")]
public class AnOptionsLabelOrdersAndFiltersTheRowsTests(PragmaticDatabases databases)
{
    private readonly IQueryFilterToggle _toggle = new QueryFilterToggle();

    /// <summary>Packed is "Packed" and "Imballata", Shipped "On the road" and "In viaggio": the two languages order them the other way round.</summary>
    [Theory]
    [MemberData(nameof(PragmaticDatabases.Dialects), MemberType = typeof(PragmaticDatabases))]
    public async Task An_enums_label_orders_the_rows_in_the_callers_language(SqlDialect dialect)
    {
        var session = await Session(dialect);
        var prefix = await SeedShipments(session);

        Assert.Equal([prefix + "-shipped", prefix + "-packed"], await Shipments(session, "en", new() { Code = prefix, StateLabelSort = SortDirection.Ascending }));
        Assert.Equal([prefix + "-packed", prefix + "-shipped"], await Shipments(session, "it", new() { Code = prefix, StateLabelSort = SortDirection.Ascending }));
        Assert.Equal([prefix + "-shipped", prefix + "-packed"], await Shipments(session, "it", new() { Code = prefix, StateLabelSort = SortDirection.Descending }));
    }

    [Theory]
    [MemberData(nameof(PragmaticDatabases.Dialects), MemberType = typeof(PragmaticDatabases))]
    public async Task An_enums_label_is_matched_in_the_callers_language(SqlDialect dialect)
    {
        var session = await Session(dialect);
        var prefix = await SeedShipments(session);

        Assert.Equal([prefix + "-shipped"], await Shipments(session, "it", new() { Code = prefix, StateLabel = "viaggio" }));
        Assert.Empty(await Shipments(session, "en", new() { Code = prefix, StateLabel = "viaggio" }));
        Assert.Equal([prefix + "-shipped"], await Shipments(session, "en", new() { Code = prefix, StateLabel = "road" }));
    }

    /// <summary>
    ///     Zephyr is "Alba" in Italian, Aurora "Zeta", Middle has only its English name: in <c>it-IT</c> the culture has none, its language orders
    ///     the first two, and Middle falls back to English between them.
    /// </summary>
    [Theory]
    [MemberData(nameof(PragmaticDatabases.Dialects), MemberType = typeof(PragmaticDatabases))]
    public async Task A_lookups_label_orders_the_rows_in_the_callers_language(SqlDialect dialect)
    {
        var session = await Session(dialect);
        var prefix = await SeedParcels(session);

        Assert.Equal([prefix + "-aurora", prefix + "-middle", prefix + "-zephyr"], await Parcels(session, "en", new() { Code = prefix, CarrierNameSort = SortDirection.Ascending }));
        Assert.Equal([prefix + "-zephyr", prefix + "-middle", prefix + "-aurora"], await Parcels(session, "it-IT", new() { Code = prefix, CarrierNameSort = SortDirection.Ascending }));
    }

    [Theory]
    [MemberData(nameof(PragmaticDatabases.Dialects), MemberType = typeof(PragmaticDatabases))]
    public async Task A_lookups_label_is_matched_in_the_callers_language(SqlDialect dialect)
    {
        var session = await Session(dialect);
        var prefix = await SeedParcels(session);

        Assert.Equal([prefix + "-zephyr"], await Parcels(session, "it", new() { Code = prefix, CarrierName = "Alba" }));
        Assert.Empty(await Parcels(session, "en", new() { Code = prefix, CarrierName = "Alba" }));
        Assert.Equal([prefix + "-middle"], await Parcels(session, "it", new() { Code = prefix, CarrierName = "Middle" }));
    }

    /// <summary>
    ///     An English interface over Italian content (#1141): a lookup's label is stored content and sorts in Italian; an enum's label ships with
    ///     the application and sorts in English.
    /// </summary>
    [Theory]
    [MemberData(nameof(PragmaticDatabases.Dialects), MemberType = typeof(PragmaticDatabases))]
    public async Task A_lookups_label_sorts_in_the_content_language_and_an_enums_in_the_interfaces(SqlDialect dialect)
    {
        var session = await Session(dialect);
        var parcels = await SeedParcels(session);
        var shipments = await SeedShipments(session);
        var context = Context("en", content: "it-IT");

        Assert.Equal([parcels + "-zephyr", parcels + "-middle", parcels + "-aurora"],
            await InContext(context, () => Parcels(session, new() { Code = parcels, CarrierNameSort = SortDirection.Ascending })));
        Assert.Equal([shipments + "-shipped", shipments + "-packed"],
            await InContext(context, () => Shipments(session, new() { Code = shipments, StateLabelSort = SortDirection.Ascending })));
    }

    /// <summary>
    ///     A label translated in none of the caller's languages sorts by a supported culture's (#1141), as the response shows it. "Nnn" falls
    ///     between Middle and Zephyr; read as no label it would sort first or last, as the database orders a null. In <c>fr-CA</c> the order is
    ///     fr-CA, fr, en, de, it: German is the fourth language the statement names.
    /// </summary>
    [Theory]
    [MemberData(nameof(PragmaticDatabases.Dialects), MemberType = typeof(PragmaticDatabases))]
    public async Task A_lookups_label_outside_the_callers_languages_sorts_by_a_supported_cultures(SqlDialect dialect)
    {
        var session = await Session(dialect);
        var prefix = await SeedParcels(session);
        var carrier = new Carrier { Name = LocalizedString.From(("de", "Nnn nur Deutsch")) };
        await session.InsertAsync(carrier);
        var parcel = new Parcel { Code = prefix + "-german" };
        parcel.SetCarrierId(carrier.Id);
        await session.InsertAsync(parcel);

        Assert.Equal([prefix + "-aurora", prefix + "-middle", prefix + "-german", prefix + "-zephyr"],
            await InContext(Context("fr-CA", content: null, supported: ["en", "it", "de", "fr"]),
                () => Parcels(session, new() { Code = prefix, CarrierNameSort = SortDirection.Ascending })));
    }

    private static I18NContext Context(string ui, string? content, string[]? supported = null) => I18NContext.FromConfig(new I18NConfig
    {
        DefaultUICulture = CultureCode.FromString(ui),
        DefaultContentCulture = content is null ? default(CultureCode?) : CultureCode.FromString(content),
        SupportedCultures = supported?.Select(CultureCode.FromString).ToList(),
    });

    private static async Task<string> SeedShipments(SqlSession session)
    {
        var prefix = "s" + Guid.NewGuid().ToString("N")[..8];
        await session.InsertAsync(new Shipment { Code = prefix + "-packed", State = ShipmentState.Packed });
        await session.InsertAsync(new Shipment { Code = prefix + "-shipped", State = ShipmentState.Shipped });
        return prefix;
    }

    private static async Task<string> SeedParcels(SqlSession session)
    {
        var prefix = "p" + Guid.NewGuid().ToString("N")[..8];
        foreach (var (name, label) in new[]
                 {
                     ("zephyr", LocalizedString.From(("en", "Zephyr"), ("it", "Alba"))),
                     ("aurora", LocalizedString.From(("en", "Aurora"), ("it", "Zeta"))),
                     ("middle", LocalizedString.From(("en", "Middle"))),
                 })
        {
            var carrier = new Carrier { Name = label };
            await session.InsertAsync(carrier);
            var parcel = new Parcel { Code = prefix + "-" + name };
            parcel.SetCarrierId(carrier.Id);
            await session.InsertAsync(parcel);
        }

        return prefix;
    }

    private static Task<string[]> Shipments(SqlSession session, string culture, ShipmentsByStateLabelQuery query)
        => InCulture(culture, () => Shipments(session, query));

    private static Task<string[]> Parcels(SqlSession session, string culture, ParcelsByCarrierQuery query)
        => InCulture(culture, () => Parcels(session, query));

    private static async Task<string[]> Shipments(SqlSession session, ShipmentsByStateLabelQuery query)
        => [.. (await new Shipment.SqlReadRepository(session).RunAsync(query)).Select(s => s.Code)];

    private static async Task<string[]> Parcels(SqlSession session, ParcelsByCarrierQuery query)
        => [.. (await new Parcel.SqlReadRepository(session).RunAsync(query)).Select(p => p.Code)];

    private Task<SqlSession> Session(SqlDialect dialect)
        => databases.SessionAsync(dialect, new PragmaticSqlFilters(new TestUser("anna"), new TenantScope(), new TestScopes(), _toggle));

    private static Task<string[]> InCulture(string culture, Func<Task<string[]>> read) => InContext(I18NContext.ForCulture(culture), read);

    private static async Task<string[]> InContext(I18NContext context, Func<Task<string[]>> read)
    {
        var before = I18NContext.Current;
        I18NContext.Current = context;
        try
        {
            return await read();
        }
        finally
        {
            I18NContext.Current = before;
        }
    }
}
