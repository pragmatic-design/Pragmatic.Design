using Microsoft.CodeAnalysis;
using Pragmatic.Persistence.Entity;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     <c>PragmaticNamingConvention</c> = <c>SnakeCase</c> on the documents engine: a Pragmatic entity's collection and the fields derived from its
///     members are in snake_case, in the document it writes and reads and in the indexes its schema declares; the key and version fields
///     (<c>_id</c>, <c>_v</c>) and a <c>[Column]</c> member keep their names, and without the property nothing changes.
/// </summary>
public class TheDocumentsEngineFollowsTheNamingConventionTests
{
    private static readonly Dictionary<string, string> SnakeCase = new() { ["PragmaticNamingConvention"] = "SnakeCase" };

    private const string DocumentsBridge = """
        namespace Pragmatic.Persistence.Documents
        {
            public static class PragmaticDocFilters { }
            public sealed class DocCompiledSpecification<T> { }
            public sealed class DocUnitOfWork { }
        }
        """;

    private const string Rooms = """
        using System.ComponentModel.DataAnnotations.Schema;

        namespace Probe.Naming
        {
            [Pragmatic.Persistence.Entity.Entity] [Pragmatic.Persistence.Entity.SoftDelete]
            public partial class GuestRoom : Pragmatic.Persistence.Entity.IEntity
            {
                public string RoomCode { get; set; } = "";
                public int BedCount { get; set; }
                [Column("SKU")] public string Sku { get; set; } = "";
            }
        }
        """;

    [Fact]
    public void UnderSnakeCase_TheCollectionAndTheDerivedFields_AreSnakeCase()
    {
        var document = Generated(SnakeCase, "Probe.Naming.GuestRoom.Document.g.cs");

        document.Should().Contain("Collection => \"guest_rooms\"");
        document.Should().Contain("\"room_code\"");
        document.Should().Contain("\"bed_count\"");
        document.Should().Contain("\"is_deleted\"");
        document.Should().NotContain("\"RoomCode\"");
        document.Should().NotContain("\"BedCount\"");
    }

    /// <summary>What the convention does not rename: the key's and the declared member's fields.</summary>
    [Fact]
    public void UnderSnakeCase_TheKeyAndTheDeclaredMember_KeepTheirFields()
    {
        var document = Generated(SnakeCase, "Probe.Naming.GuestRoom.Document.g.cs");

        document.Should().Contain("\"_id\"");
        document.Should().Contain("\"Sku\"");
        document.Should().NotContain("\"sku\"");
    }

    /// <summary>The schema's indexes name the renamed fields: an index on a field no document has would index nothing.</summary>
    [Fact]
    public void UnderSnakeCase_TheSchemasIndexes_NameTheRenamedFields()
    {
        var schema = Generated(SnakeCase, "Probe.DefaultDocSchema.DocSchema.g.cs");

        schema.Should().Contain("\"guest_rooms\"");
        schema.Should().Contain("\"IX_guest_rooms_is_deleted\", [\"is_deleted\"]");
    }

    /// <summary>Without the property the names are the ones the engine has always written.</summary>
    [Fact]
    public void WithoutTheProperty_TheNamesAreUnchanged()
    {
        var document = Generated(null, "Probe.Naming.GuestRoom.Document.g.cs");

        document.Should().Contain("Collection => \"GuestRooms\"");
        document.Should().Contain("\"RoomCode\"");
        document.Should().Contain("\"IsDeleted\"");
        Generated(null, "Probe.DefaultDocSchema.DocSchema.g.cs").Should().Contain("\"IX_GuestRooms_IsDeleted\", [\"IsDeleted\"]");
    }

    private static string Generated(IReadOnlyDictionary<string, string>? buildProperties, string hint)
    {
        var result = GeneratorTestHelper.RunGeneratorWithBuildProperties<PragmaticSourceGenerator>(Rooms + DocumentsBridge, buildProperties ?? new Dictionary<string, string>(), asHost: false, References);
        var sources = GeneratorTestHelper.GetGeneratedSourcesAsDictionary(result);
        return sources.TryGetValue(hint, out var text)
            ? text
            : throw new InvalidOperationException($"No {hint} among: " + string.Join(", ", sources.Keys.Where(k => k.StartsWith("Probe.", StringComparison.Ordinal))));
    }

    private static readonly MetadataReference[] References =
    [
        GeneratorTestHelper.FromType<EntityAttribute>(),
        GeneratorTestHelper.FromType<IEntity>(),
        GeneratorTestHelper.FromType<global::Pragmatic.Actions.Attributes.BoundaryAttribute>(),
        GeneratorTestHelper.FromType<global::Pragmatic.Persistence.Documents.DocSession>(),
        GeneratorTestHelper.FromType<global::Pragmatic.Persistence.Documents.Mongo.MongoClient>(),
        .. ByName("Pragmatic.Specification", "Pragmatic.Abstractions", "Pragmatic.Persistence.Expressions", "System.Linq.Queryable", "System.Linq.Expressions", "System.Text.Json", "System.ComponentModel.Annotations")
    ];

    private static IEnumerable<MetadataReference> ByName(params string[] names)
        => names.Select(n => GeneratorTestHelper.TryGetAssemblyReference(n)
            ?? throw new InvalidOperationException($"'{n}' does not resolve in the test process."));
}
