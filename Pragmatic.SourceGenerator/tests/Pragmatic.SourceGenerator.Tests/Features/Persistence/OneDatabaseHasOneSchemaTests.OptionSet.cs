using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     An <c>[OptionSet]</c> column of an entity in a referenced library holds the key in the host's schema: the host cannot ask the enum, so
///     the library's persistence metadata has to say so.
/// </summary>
public partial class OneDatabaseHasOneSchemaTests
{
    [Fact]
    public void AnOptionSetOfAReferencedLibrary_IsAKeyColumnInTheHostsSchema()
    {
        const string library = """
            using Pragmatic.Actions.Attributes;
            using Pragmatic.Composition.Attributes;
            using Pragmatic.Persistence.Entity;
            using Pragmatic.Persistence.OptionSets;

            namespace Shop.Orders
            {
                [Boundary] public partial class OrdersBoundary;
                [Module] public sealed class OrdersModule;

                [OptionSet]
                public enum OrderStatus { Draft = 0, [Option("sent")] Submitted = 1 }

                public enum Priority { Low, High }

                [ValueObject]
                public sealed record Route(OrderStatus Leg, Priority Urgency);
            }

            namespace Shop.Orders.Entities
            {
                [Entity] [BelongsTo<Shop.Orders.OrdersBoundary>]
                public partial class Order : IEntity
                {
                    [DefaultValue(Shop.Orders.OrderStatus.Submitted)] public Shop.Orders.OrderStatus Status { get; set; }
                    public Shop.Orders.Priority Level { get; set; }
                    public Shop.Orders.Route Way { get; set; } = new(Shop.Orders.OrderStatus.Draft, Shop.Orders.Priority.Low);
                }
            }
            """;
        const string host = """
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
        var orders = EfCoreLibrary("Shop.Orders", library);
        var output = Run([host, EfCoreGate, PostgreSql], [orders]);

        var columns = Read(Generated(output, "_Infra.Persistence.SchemaMetadata.OrdersDatabase.g.cs"), "OrdersDatabaseSchema")
            .Tables.Single(t => t.Name == "Orders").Columns;
        var status = columns.Single(c => c.Name == "Status");
        status.SqlType.Should().Be("varchar(64)");
        status.DefaultValue.Should().Be("'sent'");
        columns.Single(c => c.Name == "Level").SqlType.Should().Be("integer", "the control: a plain enum keeps its number");
        columns.Single(c => c.Name == "Way_Leg").SqlType.Should().Be("varchar(64)", "inside a value object too, as the EF configuration converts it");
        columns.Single(c => c.Name == "Way_Urgency").SqlType.Should().Be("integer", "and the plain enum beside it keeps its number");
    }

    /// <summary>
    ///     <paramref name="source" /> compiled as an EF Core library with what the generator writes into it: unlike <see cref="Library" />,
    ///     its generated repositories need EF Core itself, so it references every assembly this suite runs with.
    /// </summary>
    private static MetadataReference EfCoreLibrary(string name, string source, IReadOnlyDictionary<string, string>? buildProperties = null, MetadataReference[]? libraries = null)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path)).Concat(libraries ?? []);
        var compilation = CSharpCompilation.Create(name, [CSharpSyntaxTree.ParseText("global using System;\n" + source, new CSharpParseOptions(LanguageVersion.Latest))],
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        Driver(buildProperties).RunGeneratorsAndUpdateCompilation(compilation, out var generated, out _);
        using var image = new MemoryStream();
        var emitted = generated.Emit(image);
        if (!emitted.Success)
            throw new InvalidOperationException($"The library {name} does not compile: " + string.Join("; ", emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        return MetadataReference.CreateFromImage(image.ToArray());
    }
}
