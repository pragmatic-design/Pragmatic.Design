using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     A package adopted with <c>[UsePackage]</c> under <c>PragmaticNamingConvention</c> = <c>SnakeCase</c>: compiled without the property, as a
///     package is, it keeps its table and columns, which its rows name on the other engines; and its default convention is not a mismatch.
/// </summary>
public partial class OneDatabaseHasOneSchemaTests
{
    private const string ANotesPackage = """
        using Pragmatic.Persistence.Entity;

        namespace Contoso.Notes
        {
            public sealed class NotesPackage : Pragmatic.Composition.IPackageDefinition
            {
                public static string PackageName => "Notes";
                public static string? RoutePrefix => null;
                public static string? Description => null;
            }

            [Entity]
            public partial class StickyNote : IEntity { public string NoteText { get; set; } = ""; }
        }
        """;

    private const string AnOrderBookAdoptingNotes = """
        using Pragmatic.Actions.Attributes;
        using Pragmatic.Composition.Attributes;
        using Pragmatic.Persistence.Entity;

        namespace Shop.Orders
        {
            [Boundary] public partial class OrdersBoundary;
            [Module] [UsePackage<Contoso.Notes.NotesPackage, OrdersBoundary>] public sealed class OrdersModule;
        }

        namespace Shop.Orders.Entities
        {
            [Entity] [BelongsTo<Shop.Orders.OrdersBoundary>]
            public partial class OrderLine : IEntity { public string ProductCode { get; set; } = ""; }
        }
        """;

    [Fact]
    public void UnderSnakeCase_AnAdoptedPackage_IsNoMismatch_AndKeepsItsTableAndColumns()
    {
        var notes = EfCoreLibrary("Contoso.Notes.Package", ANotesPackage);
        var orders = EfCoreLibrary("Shop.Orders", AnOrderBookAdoptingNotes, SnakeCase, [notes]);
        var (output, diagnostics) = RunWithDiagnostics([AnOrderBookHost, EfCoreGate, PostgreSql], [orders, notes], SnakeCase);

        diagnostics.Where(d => d.Id == "PRAG0656").Should().BeEmpty("a package keeps its names under any convention, so its default is no mismatch");

        var tables = Read(Generated(output, "_Infra.Persistence.SchemaMetadata.OrdersDatabase.g.cs"), "OrdersDatabaseSchema").Tables;
        tables.Select(t => t.Name).Order(StringComparer.Ordinal).Should().Equal(["StickyNotes", "order_lines"],
            "the application's table follows the convention, the package's keeps its name");
        tables.Single(t => t.Name == "StickyNotes").Columns.Select(c => c.Name).Should().Equal(["PersistenceId", "NoteText"]);

        Generated(output, "EntityConfig.Contoso.Notes.StickyNote.g.cs").Should().Contain("builder.ToTable(\"StickyNotes\");",
            "EF Core queries the table the schema creates");
        Generated(output, "DbContext.Orders.g.cs").Should().NotContain("typeof(global::Contoso.Notes.StickyNote)",
            "the columns EF Core derives for the package's entity are not renamed at runtime either");
    }
}
