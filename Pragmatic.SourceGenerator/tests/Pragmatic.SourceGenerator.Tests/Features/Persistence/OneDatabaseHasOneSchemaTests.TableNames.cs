using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     An entity's <c>[Table]</c> names its table once: the schema the migrator creates, the keys that point at it from the schema, and
///     the table EF Core queries all read the same name.
/// </summary>
/// <remarks>
///     The schema honoured the attribute and EF Core did not, so the migrator created <c>catalogue_items</c> while every query asked
///     for <c>Products</c>: a clean build, a host that started, and 42P01 on the first read. The keys that point at the table from
///     elsewhere in the schema pluralised the type's name as well, so a constraint named a table the same migration never created.
/// </remarks>
public partial class OneDatabaseHasOneSchemaTests
{
    private const string ACatalogueWithItsOwnTableName = """
        using Pragmatic.Actions.Attributes;
        using Pragmatic.Composition.Attributes;
        using Pragmatic.Persistence.Entity;
        using System.ComponentModel.DataAnnotations.Schema;

        namespace Shop.Catalog
        {
            [Boundary] public partial class CatalogBoundary;
            [Module] public sealed class CatalogModule;
        }

        namespace Shop.Catalog.Entities
        {
            [Entity] [BelongsTo<Shop.Catalog.CatalogBoundary>]
            [Table("catalogue_items", Schema = "shop")]
            public partial class Product : IEntity { public string Name { get; set; } = ""; }

            [Entity] [BelongsTo<Shop.Catalog.CatalogBoundary>]
            [Relation.ManyToOne<Product>]
            [Relation.ManyToMany<Product>.WithNavigation("Related")]
            public partial class Review : IEntity { public string Text { get; set; } = ""; }
        }
        """;

    private const string ACatalogueHost = """
        using Pragmatic.Composition.Attributes;
        using Pragmatic.Composition.Database;
        using Pragmatic.Composition.Enums;

        namespace Shop.Host
        {
            [PragmaticDatabase(Provider = DatabaseProvider.PostgreSql, ConfigKey = "ConnectionStrings:Catalog")]
            public sealed class CatalogDatabase : PragmaticDatabase;

            [Module] [Include<Shop.Catalog.CatalogModule, CatalogDatabase>]
            public sealed class HostModule;

            public static class Program { public static void Main() { } }
        }
        """;

    [Fact]
    public void ATableAttribute_NamesTheTableTheSchemaCreates_AndTheKeysThatPointAtIt()
    {
        var catalog = EfCoreLibrary("Shop.Catalog", ACatalogueWithItsOwnTableName);
        var output = Run([ACatalogueHost, EfCoreGate, PostgreSql], [catalog]);

        var tables = Read(Generated(output, "_Infra.Persistence.SchemaMetadata.CatalogDatabase.g.cs"), "CatalogDatabaseSchema").Tables;

        var products = tables.Single(t => t.Name == "catalogue_items");
        products.SchemaName.Should().Be("shop", "the schema [Table] names");
        tables.Should().NotContain(t => t.Name == "Products", "the pluralised name is the one the attribute replaces");

        tables.Single(t => t.Name == "Reviews").ForeignKeys.Select(f => f.ReferencedTable).Should().Equal(["catalogue_items"],
            "a key that points at the product points at the table the same migration creates");

        tables.Single(t => t.ForeignKeys.Length == 2).ForeignKeys.Select(f => f.ReferencedTable).Order(StringComparer.Ordinal)
            .Should().Equal(["Reviews", "catalogue_items"], "and so does each side of a join table; Reviews is the control");
    }

    [Fact]
    public void ATableAttribute_NamesTheTableEfCoreQueries()
    {
        var catalog = EfCoreLibrary("Shop.Catalog", ACatalogueWithItsOwnTableName);
        var output = Run([ACatalogueHost, EfCoreGate, PostgreSql], [catalog]);

        Generated(output, "EntityConfig.Shop.Catalog.Entities.Product.g.cs")
            .Should().Contain("builder.ToTable(\"catalogue_items\", \"shop\");", "EF Core queries the table the schema creates");
        Generated(output, "EntityConfig.Shop.Catalog.Entities.Review.g.cs")
            .Should().Contain("builder.ToTable(\"Reviews\");", "the control: without the attribute the name is still the pluralised one");
    }
}
