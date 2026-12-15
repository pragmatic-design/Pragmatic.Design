using Microsoft.CodeAnalysis;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     <c>PragmaticNamingConvention</c> set to <c>SnakeCase</c> names an entity's table and columns in snake_case in the schema the migrator
///     creates and in the table EF Core queries; a name <c>[Table]</c> or <c>[Column]</c> declares is kept as written.
/// </summary>
public partial class OneDatabaseHasOneSchemaTests
{
    private static readonly Dictionary<string, string> SnakeCase = new() { ["PragmaticNamingConvention"] = "SnakeCase" };

    private const string AnOrderBook = """
        using Pragmatic.Actions.Attributes;
        using Pragmatic.Composition.Attributes;
        using Pragmatic.Persistence.Entity;
        using System.ComponentModel.DataAnnotations.Schema;

        namespace Shop.Orders
        {
            [Boundary] public partial class OrdersBoundary;
            [Module] public sealed class OrdersModule;
        }

        namespace Shop.Orders.Entities
        {
            [Entity] [BelongsTo<Shop.Orders.OrdersBoundary>]
            public partial class OrderLine : IEntity
            {
                public string ProductCode { get; set; } = "";
                [Column("SKU")] public string Sku { get; set; } = "";
            }

            [Entity] [BelongsTo<Shop.Orders.OrdersBoundary>]
            [Relation.ManyToOne<OrderLine>]
            public partial class Shipment : IEntity { public string TrackingNumber { get; set; } = ""; }

            [Entity] [BelongsTo<Shop.Orders.OrdersBoundary>]
            [Table("LegacyNotes")]
            public partial class Note : IEntity { public string NoteBody { get; set; } = ""; }
        }
        """;

    private const string AnOrderBookHost = """
        using Pragmatic.Composition.Attributes;
        using Pragmatic.Composition.Database;
        using Pragmatic.Composition.Enums;

        namespace Shop.Host
        {
            [PragmaticDatabase(Provider = DatabaseProvider.PostgreSql, ConfigKey = "ConnectionStrings:Orders")]
            public sealed class OrdersDatabase : PragmaticDatabase;

            [Module] [Include<Shop.Orders.OrdersModule, OrdersDatabase>]
            public sealed class HostModule;

            public static class Program { public static void Main() { } }
        }
        """;

    [Fact]
    public void SnakeCase_NamesTheTablesAndColumnsTheSchemaCreates()
    {
        var orders = EfCoreLibrary("Shop.Orders", AnOrderBook, SnakeCase);
        var output = Run([AnOrderBookHost, EfCoreGate, PostgreSql], [orders], SnakeCase);

        var tables = Read(Generated(output, "_Infra.Persistence.SchemaMetadata.OrdersDatabase.g.cs"), "OrdersDatabaseSchema").Tables;

        tables.Select(t => t.Name).Order(StringComparer.Ordinal).Should().Equal(["LegacyNotes", "order_lines", "shipments"],
            "a derived table name is snake_case, and the one [Table] declares is kept as written");

        tables.Single(t => t.Name == "order_lines").Columns.Select(c => c.Name)
            .Should().Equal(["persistence_id", "product_code", "SKU"], "a derived column is snake_case, and the one [Column] declares is kept");
        tables.Single(t => t.Name == "LegacyNotes").Columns.Select(c => c.Name)
            .Should().Equal(["persistence_id", "note_body"], "a declared table name does not stop its columns following the convention");

        var shipments = tables.Single(t => t.Name == "shipments");
        shipments.Columns.Select(c => c.Name).Should().Contain("order_line_id", "the key a relation adds is a derived column too");

        var key = shipments.ForeignKeys.Single();
        (key.Column, key.ReferencedTable, key.ReferencedColumn).Should().Be(("order_line_id", "order_lines", "persistence_id"),
            "a key names the columns and the table the same schema creates");
        key.Name.Should().Be("FK_shipments_order_line_id_order_lines", "a constraint's name is composed of the names the table has");

        shipments.Indexes.Select(i => i.Name).Should().Contain("IX_shipments_order_line_id",
            "the name EF Core derives for the same index from the same table and columns");
    }

    [Fact]
    public void SnakeCase_NamesTheTableEfCoreQueries()
    {
        var orders = EfCoreLibrary("Shop.Orders", AnOrderBook, SnakeCase);
        var output = Run([AnOrderBookHost, EfCoreGate, PostgreSql], [orders], SnakeCase);

        Generated(output, "EntityConfig.Shop.Orders.Entities.OrderLine.g.cs")
            .Should().Contain("builder.ToTable(\"order_lines\");", "EF Core queries the table the schema creates");
        Generated(output, "EntityConfig.Shop.Orders.Entities.Note.g.cs")
            .Should().Contain("builder.ToTable(\"LegacyNotes\");", "a table [Table] names is the one EF Core queries, convention or not");
    }

    /// <summary>
    ///     A module built with the convention, in a host built without it: the module's own names and the host's disagree, and the host says
    ///     so instead of creating one table and querying another.
    /// </summary>
    [Fact]
    public void AModuleOnAnotherConvention_IsRefusedByTheHost()
    {
        var orders = EfCoreLibrary("Shop.Orders", AnOrderBook, SnakeCase);
        var (_, diagnostics) = RunWithDiagnostics([AnOrderBookHost, EfCoreGate, PostgreSql], [orders]);

        var mismatch = diagnostics.Where(d => d.Id == "PRAG0656").Should().ContainSingle().Subject;
        mismatch.Severity.Should().Be(DiagnosticSeverity.Error);
        mismatch.GetMessage().Should().Contain("'Shop.Orders'").And.Contain("'SnakeCase'").And.Contain("'(default)'");
    }

    /// <summary>The control: the same module under a host that shares its convention, and under one that shares the default.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AModuleOnTheHostsConvention_IsAccepted(bool snakeCase)
    {
        var properties = snakeCase ? SnakeCase : null;
        var orders = EfCoreLibrary("Shop.Orders", AnOrderBook, properties);
        var (_, diagnostics) = RunWithDiagnostics([AnOrderBookHost, EfCoreGate, PostgreSql], [orders], properties);

        diagnostics.Where(d => d.Id == "PRAG0656").Should().BeEmpty();
    }

    [Fact]
    public void WithoutTheProperty_TheNamesAreTheTypesAndMembers()
    {
        var orders = EfCoreLibrary("Shop.Orders", AnOrderBook);
        var output = Run([AnOrderBookHost, EfCoreGate, PostgreSql], [orders]);

        var tables = Read(Generated(output, "_Infra.Persistence.SchemaMetadata.OrdersDatabase.g.cs"), "OrdersDatabaseSchema").Tables;

        tables.Select(t => t.Name).Order(StringComparer.Ordinal).Should().Equal(["LegacyNotes", "OrderLines", "Shipments"]);
        tables.Single(t => t.Name == "OrderLines").Columns.Select(c => c.Name).Should().Equal(["PersistenceId", "ProductCode", "SKU"]);
        Generated(output, "EntityConfig.Shop.Orders.Entities.OrderLine.g.cs").Should().Contain("builder.ToTable(\"OrderLines\");");
    }
}
