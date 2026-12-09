using Pragmatic.Persistence.Sql;
using Xunit;

namespace PragmaticEntities.Tests;

/// <summary>
///     An <c>[OptionSet]</c> member of an entity the Sql engine persists is stored as its key, as EF Core's branch stores it: written, read back,
///     and compared in a chain with an enum constant, which binds the key. On the five databases.
/// </summary>
[Collection("pragmatic databases")]
public class AnOptionSetIsStoredAsItsKeyTests(PragmaticDatabases databases)
{
    [Theory]
    [MemberData(nameof(PragmaticDatabases.Dialects), MemberType = typeof(PragmaticDatabases))]
    public async Task An_option_set_round_trips_and_is_compared_as_its_key(SqlDialect dialect)
    {
        using var session = await databases.SessionAsync(dialect, null);
        var code = "S-" + Guid.NewGuid().ToString("N")[..8];
        await session.InsertAsync(new Shipment { Code = code, State = ShipmentState.Shipped, Previous = ShipmentState.Packed });
        await session.InsertAsync(new Shipment { Code = code, State = ShipmentState.Delivered });

        var shipped = await session.Query<Shipment>()
            .Where((s, c) => s.Code == c && s.State == ShipmentState.Shipped, code)
            .ToListAsync();

        var only = Assert.Single(shipped);
        Assert.Equal((ShipmentState.Shipped, (ShipmentState?)ShipmentState.Packed), (only.State, only.Previous));
        var delivered = await session.Query<Shipment>().FirstOrDefaultAsync((s, c) => s.Code == c && s.State == ShipmentState.Delivered, code);
        Assert.Null(delivered!.Previous);
    }

    /// <summary>What the column holds is the key, as text: a renamed or reordered member would leave the row readable.</summary>
    [Fact]
    public async Task The_column_holds_the_key()
    {
        using var session = ShapeRoundTripTests.Open(null);
        await session.InsertAsync(new Shipment { Code = "S-1", State = ShipmentState.Shipped });

        var byKey = await session.Sql<Shipment>($"SELECT * FROM \"Shipments\" WHERE \"State\" = {"on-the-road"}").ToListAsync();

        Assert.Equal("S-1", Assert.Single(byKey).Code);
    }
}
