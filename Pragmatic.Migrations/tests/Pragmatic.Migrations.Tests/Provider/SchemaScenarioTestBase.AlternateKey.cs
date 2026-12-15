#pragma warning disable CA2007 // ConfigureAwait in test code

using System.Collections.Immutable;
using System.Data.Common;
using Pragmatic.Testing.Assertions;
using Pragmatic.Migrations.Schema;

namespace Pragmatic.Migrations.Tests.Provider;

public abstract partial class SchemaScenarioTestBase
{
    // ===========================================================================================
    // Scenario 30: a foreign key to a unique column that is not the key (a relation to a logic key, #1174)
    // ===========================================================================================

    /// <summary>
    ///     A foreign key that refers to a unique column other than the primary key is created and enforced, converges, and goes away with
    ///     the index under it.
    /// </summary>
    /// <remarks>
    ///     ⚠️ Oracle refers only to a primary key or a unique constraint (ORA-02270), and the schema declares a unique index: the constraint
    ///     the generator adds over it must neither reappear in the diff nor stop the index from being dropped (ORA-02429).
    /// </remarks>
    [Fact]
    public virtual async Task Scenario30_AForeignKeyToAUniqueColumn_IsEnforcedConvergesAndDrops()
    {
        await using var conn = await CreateConnectionAsync();
        var schema = MakeSchema(Countries(unique: true), Addresses(foreignKey: true));

        var applied = await ApplySchemaAsync(conn, schema);
        applied.Success.Should().BeTrue(applied.Error);

        await ExecuteAsync(conn, """INSERT INTO "Countries" ("Id", "Code") VALUES ('0195b0d6-0000-7000-8000-000000000001', 'IT')""");
        await ExecuteAsync(conn, """INSERT INTO "Addresses" ("Id", "CountryCode") VALUES ('0195b0d6-0000-7000-8000-000000000002', 'IT')""");
        var unknown = () => ExecuteAsync(conn, """INSERT INTO "Addresses" ("Id", "CountryCode") VALUES ('0195b0d6-0000-7000-8000-000000000003', 'XX')""");
        await unknown.Should().ThrowAsync<DbException>();

        _diffEngine.ComputeDiff(schema, await CreateIntrospector().IntrospectAsync(conn)).Changes
            .Select(change => change.ToString()).Should().BeEmpty("the database holds exactly what was applied");
        var again = await ApplySchemaAsync(conn, schema);
        again.Success.Should().BeTrue(again.Error);
        again.ChangesApplied.Should().Be(0, "an up-to-date schema has nothing to apply");

        var without = MakeSchema(Countries(unique: false), Addresses(foreignKey: false));
        var dropped = await ApplySchemaAsync(conn, without);
        dropped.Success.Should().BeTrue(dropped.Error);
        _diffEngine.ComputeDiff(without, await CreateIntrospector().IntrospectAsync(conn)).Changes
            .Select(change => change.ToString()).Should().BeEmpty("the foreign key and the index under it are gone");
    }

    private TableSchema Countries(bool unique) => new("Countries", null,
        ImmutableArray.Create(
            new ColumnSchema("Id", PkType(), false, true),
            new ColumnSchema("Code", IndexableTextType(), false, false)),
        unique ? ImmutableArray.Create(new IndexSchema("IX_Countries_Code", ImmutableArray.Create("Code"), true)) : [],
        []);

    private TableSchema Addresses(bool foreignKey) => new("Addresses", null,
        ImmutableArray.Create(
            new ColumnSchema("Id", PkType(), false, true),
            new ColumnSchema("CountryCode", IndexableTextType(), false, false)),
        ImmutableArray.Create(new IndexSchema("IX_Addresses_CountryCode", ImmutableArray.Create("CountryCode"))),
        foreignKey ? ImmutableArray.Create(new ForeignKeySchema("FK_Addresses_CountryCode_Countries", "CountryCode", "Countries", "Code", ReferentialAction.Restrict)) : []);
}
