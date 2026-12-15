using Microsoft.CodeAnalysis;
using Pragmatic.Migrations.Schema;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     A relation that targets the principal's logic key (<c>ToLogicKey = true</c>): the dependent holds the natural key, typed as
///     the logic key, and the database checks it with a foreign key against that column, which becomes an alternate key.
/// </summary>
public partial class OneDatabaseHasOneSchemaTests
{
    private const string Geography = """
        using Pragmatic.Actions.Attributes;
        using Pragmatic.Persistence.Entity;

        namespace Shop.Geo { [Boundary] [PersistenceEngine(PersistenceEngineKind.EfCore)] public partial class GeoBoundary; }

        namespace Shop.Geo.Entities
        {
            [Entity] [BelongsTo<Shop.Geo.GeoBoundary>] [SoftDelete]
            public partial class Country : IEntity
            {
                [LogicKey] public string Code { get; set; } = "";
                public string Name { get; set; } = "";
            }

            [Entity] [BelongsTo<Shop.Geo.GeoBoundary>]
            [Relation.ManyToOne<Country>(ToLogicKey = true)]
            public partial class Address : IEntity { public string Street { get; set; } = ""; }
        }
        """;

    [Fact]
    public void ARelationToTheLogicKey_HoldsTheNaturalKey_TypedAsTheLogicKey()
    {
        var output = Run([Geography, EfCoreGate, PostgreSql, Host]);

        var relations = Generated(output, "Address.Relations.g.cs");
        relations.Should().Contain("public string CountryCode { get; private set; }",
            "the dependent holds the principal's code, named after the navigation and the logic key, and typed as the logic key");
        relations.Should().NotContain("CountryId", "the technical key is not what this relation points at");
    }

    [Fact]
    public void ARelationToTheLogicKey_IsConfiguredAgainstThePrincipalKey_OnEfCore()
    {
        var output = Run([Geography, EfCoreGate, PostgreSql, Host]);

        var configuration = Generated(output, "EntityConfig.Shop.Geo.Entities.Address.g.cs");
        configuration.Should().Contain(".HasForeignKey(e => e.CountryCode)");
        configuration.Should().Contain(".HasPrincipalKey(e => e.Code)",
            "EF Core joins on the code, and makes it an alternate key of Country");
    }

    [Fact]
    public void ARelationToTheLogicKey_HasAForeignKeyOnTheLogicKeyColumn_WhichIsUniqueForEveryRow()
    {
        var output = Run([Geography, EfCoreGate, PostgreSql, Host]);

        var schema = Read(Generated(output, "_Infra.Persistence.SchemaMetadata.g.cs"));
        var addresses = schema.Tables.Single(t => t.Name == "Addresses");
        addresses.Columns.Single(c => c.Name == "CountryCode").SqlType.Should().Be("text");
        var foreignKey = addresses.ForeignKeys.Single();
        (foreignKey.Column, foreignKey.ReferencedTable, foreignKey.ReferencedColumn).Should().Be(("CountryCode", "Countries", "Code"));

        var code = schema.Tables.Single(t => t.Name == "Countries").Indexes.Where(i => i.Columns.SequenceEqual(["Code"])).ToList();
        code.Should().HaveCount(1, "one unique index holds the code");
        code[0].IsUnique.Should().BeTrue();
        code[0].Filter.Should().BeNull(
            "a foreign key can only point at a key unique for every row: a code a row refers to stays taken when its country is soft-deleted");
    }

    /// <summary>
    ///     Under the snake_case convention the key is pointed at the logic key before the names are converted, so both ends of it, and the
    ///     alternate key, carry the names the schema creates.
    /// </summary>
    [Fact]
    public void ARelationToTheLogicKey_UnderSnakeCase_RefersToTheRenamedColumns()
    {
        var schema = Read(Generated(Run([Geography, EfCoreGate, PostgreSql, Host], null, SnakeCase), "_Infra.Persistence.SchemaMetadata.g.cs"));

        var addresses = schema.Tables.Single(t => t.Name == "addresses");
        addresses.Columns.Single(c => c.Name == "country_code").SqlType.Should().Be("text", "the key is typed as the logic key it holds");
        var foreignKey = addresses.ForeignKeys.Single();
        (foreignKey.Column, foreignKey.ReferencedTable, foreignKey.ReferencedColumn).Should().Be(("country_code", "countries", "code"),
            "both ends of the key are named as the schema creates them");

        var code = schema.Tables.Single(t => t.Name == "countries").Indexes.Where(i => i.Columns.SequenceEqual(["code"])).ToList();
        code.Should().HaveCount(1, "one unique index holds the code, under its converted name");
        code[0].Filter.Should().BeNull("the alternate key a foreign key points at is unique for every row");
    }

    /// <summary>
    ///     What the migrator runs for the two tables from an empty database: the code's unique index, unfiltered, and the foreign key
    ///     against it. Oracle's unique constraint over that index is proved on the database (<c>Scenario30</c> of the migrations' suite).
    /// </summary>
    [Fact]
    public Task ARelationToTheLogicKey_IsMigratedAsAnAlternateKeyAndAForeignKey()
    {
        var schema = Read(Generated(Run([Geography, EfCoreGate, PostgreSql, Host]), "_Infra.Persistence.SchemaMetadata.g.cs"));
        var geography = new SchemaVersion([.. schema.Tables.Where(t => t.Name is "Countries" or "Addresses")]);
        var diff = new Pragmatic.Migrations.Diff.SchemaDiffEngine().ComputeDiff(geography, null);

        return Verify(new Pragmatic.Migrations.Sql.PostgreSqlMigrationGenerator().GenerateScript(diff)).ScrubLinesContaining("-- Generated:");
    }
}
