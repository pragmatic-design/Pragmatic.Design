using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Pragmatic.Actions.Attributes;
using Pragmatic.Composition.Attributes;
using Pragmatic.Internationalization.Providers;
using Pragmatic.Migrations.Schema;
using Pragmatic.Persistence.Entity;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     The tables and columns the migrator creates are the ones EF Core's model reads, with or without <c>PragmaticNamingConvention</c>:
///     the generated context is built under PostgreSQL's conventions and compared with the generated schema, column by column.
/// </summary>
/// <remarks>
///     The schema names the columns from the generator's metadata and EF Core derives them from the configurations; under snake_case
///     both rename them, by one rule. A column either side renames and the other does not is a 42703 at the first read, and only a
///     comparison of the two finds it before a database does.
/// </remarks>
public class TheSchemaIsTheEfModelUnderANamingConventionTests
{
    private const string Source = """
        global using System;
        using System.ComponentModel.DataAnnotations.Schema;
        using Pragmatic.Actions.Attributes;
        using Pragmatic.Persistence.Entity;

        namespace Shop.Orders
        {
            [Boundary]
            public partial class OrdersBoundary;

            [ValueObject]
            public sealed record Address(string StreetLine, string PostCode);

            [Entity]
            [Unique(nameof(ProductCode))]
            public partial class OrderLine : IEntity
            {
                public string ProductCode { get; set; } = "";
                [Column("SKU")] public string Sku { get; set; } = "";
                public Address ShipTo { get; set; } = new("", "");
            }

            [Entity]
            [Relation.ManyToOne<OrderLine>]
            public partial class Shipment : IEntity { public string TrackingNumber { get; set; } = ""; }

            [Entity]
            [Table("LegacyNotes")]
            [Relation.ManyToMany<OrderLine>.WithNavigation("Lines")]
            public partial class Note : IEntity { public string NoteBody { get; set; } = ""; }

            [Entity]
            [Inheritance(InheritanceStrategy.Tph)]
            public partial class Fee : IEntity { public decimal FeeAmount { get; set; } }

            [Entity]
            public partial class ServiceFee : Fee { public string ServiceName { get; set; } = ""; }

            [Entity]
            [Inheritance(InheritanceStrategy.Tph, DiscriminatorColumn = "PaymentKind")]
            public partial class Payment : IEntity { public decimal PaidAmount { get; set; } }

            [Entity]
            public partial class CardPayment : Payment { public string CardHolder { get; set; } = ""; }

            [Entity]
            [Inheritance(InheritanceStrategy.Tpt)]
            public partial class Vehicle : IEntity { public string PlateNumber { get; set; } = ""; }

            [Entity]
            public partial class DeliveryVan : Vehicle { public int CargoVolume { get; set; } }

            public static class Program { public static void Main() { } }
        }
        """;

    private static readonly MetadataReference[] References =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path)),
        .. new[]
            {
                typeof(EntityAttribute), typeof(BoundaryAttribute), typeof(ModuleAttribute), typeof(ILocalizationProvider), typeof(SchemaVersion),
                typeof(Pragmatic.Persistence.EFCore.PragmaticDbContextAttribute), typeof(RelationalEntityTypeBuilderExtensions),
                typeof(NpgsqlDbContextOptionsBuilderExtensions),
            }
            .Select(t => t.Assembly.Location).Distinct()
            .Where(location => !((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Contains(location, StringComparison.OrdinalIgnoreCase))
            .Select(location => (MetadataReference)MetadataReference.CreateFromFile(location)),
    ];

    private static readonly Lazy<Assembly> SnakeCaseHost = new(() => Compile(new Dictionary<string, string> { ["PragmaticNamingConvention"] = "SnakeCase" }));
    private static readonly Lazy<Assembly> DefaultHost = new(() => Compile(new Dictionary<string, string>()));

    private static Assembly Host(bool snakeCase) => snakeCase ? SnakeCaseHost.Value : DefaultHost.Value;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EveryColumnTheModelReads_IsAColumnTheSchemaCreates_AndNoOther(bool snakeCase)
    {
        var host = Host(snakeCase);
        var ef = EfColumns(host);
        var schema = SchemaColumns(host);

        ef.Except(schema).Should().BeEmpty("a column EF Core reads and the migrator never creates is a 42703 at the first read");
        schema.Except(ef).Should().BeEmpty("a column the migrator creates and EF Core never writes is a NOT NULL violation at the first insert");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheUniqueIndex_HasTheSameNameAndColumnsInBoth(bool snakeCase)
    {
        var host = Host(snakeCase);

        var unique = EfIndexes(host).Where(i => i.Contains("product_code", StringComparison.Ordinal) || i.Contains("ProductCode", StringComparison.Ordinal)).ToList();
        unique.Should().HaveCount(1, "the control: [Unique] puts one index on the model");
        SchemaIndexes(host).Should().Contain(unique[0], "the unique-violation classifier finds the index by the name the database reports");
    }

    /// <summary>The control: the comparison is made over the shapes that rename differently, so equal lists are not two empty ones.</summary>
    [Fact]
    public void UnderSnakeCase_TheColumnsAreRenamed_AndTheDeclaredOnesAreNot()
    {
        var columns = EfColumns(Host(snakeCase: true));

        columns.Should().Contain([
            "order_lines.product_code", "order_lines.SKU", "order_lines.ship_to_street_line", "shipments.order_line_id",
            "LegacyNotes.note_body", "fees.discriminator", "fees.service_name",
            "payments.PaymentKind", "payments.card_holder", "vehicles.plate_number", "delivery_vans.cargo_volume",
        ]);
        columns.Should().Contain(c => c.EndsWith(".persistence_id", StringComparison.Ordinal));
        columns.Should().NotContain(c => c.StartsWith("note_order_line", StringComparison.Ordinal) && c.Any(char.IsUpper),
            "the join table's columns are derived too");
    }

    private static List<string> EfColumns(Assembly host)
    {
        using var context = Context(host);
        return context.Model.GetEntityTypes()
            .Where(e => e.GetTableName() is not null && !e.GetTableName()!.StartsWith("__", StringComparison.Ordinal))
            .SelectMany(e =>
            {
                var table = StoreObjectIdentifier.Table(e.GetTableName()!, e.GetSchema());
                return e.GetProperties().Select(p => p.GetColumnName(table))
                    .Concat(e.GetComplexProperties().SelectMany(c => c.ComplexType.GetProperties()).Select(p => p.GetColumnName(table)))
                    .Where(column => column is not null)
                    .Select(column => $"{table.Name}.{column}");
            })
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    private static List<string> SchemaColumns(Assembly host)
        => Schema(host).Tables.Where(t => !t.Name.StartsWith("__", StringComparison.Ordinal))
            .SelectMany(t => t.Columns.Select(c => $"{t.Name}.{c.Name}"))
            .Order(StringComparer.Ordinal)
            .ToList();

    private static List<string> EfIndexes(Assembly host)
    {
        using var context = Context(host);
        return context.Model.GetEntityTypes()
            .SelectMany(e => e.GetDeclaredIndexes().Where(i => i.IsUnique)
                .Select(i => $"{e.GetTableName()}.{i.GetDatabaseName()}({string.Join(",", i.Properties.Select(p => p.GetColumnName()))})"))
            .ToList();
    }

    private static List<string> SchemaIndexes(Assembly host)
        => Schema(host).Tables.SelectMany(t => t.Indexes.Select(i => $"{t.Name}.{i.Name}({string.Join(",", i.Columns)})")).ToList();

    private static SchemaVersion Schema(Assembly host)
        => (SchemaVersion)host.GetTypes().Single(t => t.Name == "DefaultSchema")
            .GetField("Current", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;

    /// <summary>The generated context, under PostgreSQL's conventions: the model is built, no connection is opened.</summary>
    private static DbContext Context(Assembly host)
    {
        var type = host.GetTypes().Single(t => t.Name == "OrdersDbContext");
        var options = (DbContextOptions)Activator.CreateInstance(typeof(DbContextOptions<>).MakeGenericType(type))!;
        options = new DbContextOptionsBuilder(options).UseNpgsql("Host=unused").Options;
        return (DbContext)Activator.CreateInstance(type, [options, .. type.GetConstructors().Single().GetParameters().Skip(1).Select(_ => (object?)null)])!;
    }

    private static Assembly Compile(Dictionary<string, string> buildProperties)
    {
        var result = GeneratorTestHelper.RunGeneratorWithBuildProperties<PragmaticSourceGenerator>(Source, buildProperties, asHost: true, References);
        using var image = new MemoryStream();
        var emitted = result.OutputCompilation.Emit(image);
        emitted.Success.Should().BeTrue(string.Join("; ", emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(10)));
        return Assembly.Load(image.ToArray());
    }
}
