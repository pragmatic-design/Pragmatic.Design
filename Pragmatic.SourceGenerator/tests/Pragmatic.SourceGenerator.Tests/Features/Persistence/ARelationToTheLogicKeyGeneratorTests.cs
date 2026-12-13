using Microsoft.CodeAnalysis;
using Pragmatic.Actions.Attributes;
using Pragmatic.Composition.Attributes;
using Pragmatic.Persistence.Entity;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     <c>[Relation.ManyToOne&lt;T&gt;(ToLogicKey = true)]</c> (#1174): the EF Core configuration compiles against the key, in the host and from a
///     module the host references, and PRAG0657 refuses the shapes where the logic key cannot stand for the row. The schema is measured in
///     <c>OneDatabaseHasOneSchemaTests</c>, the databases in <c>ARelationToTheLogicKeyTests</c>.
/// </summary>
public class ARelationToTheLogicKeyGeneratorTests
{
    private static readonly MetadataReference[] References =
    [
        GeneratorTestHelper.FromType<IEntity>(),
        GeneratorTestHelper.FromType<EntityAttribute>(),
        GeneratorTestHelper.FromType<BoundaryAttribute>(),
        GeneratorTestHelper.FromType<ModuleAttribute>(),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.EFCore.PragmaticDbContextAttribute>(),
        .. ByName(
            "System.Text.Json",
            "System.ComponentModel.TypeConverter",
            "System.Linq",
            "System.Linq.Queryable",
            "System.Linq.Expressions",
            "System.ComponentModel.Annotations",
            "Microsoft.EntityFrameworkCore",
            "Microsoft.EntityFrameworkCore.Abstractions",
            "Microsoft.EntityFrameworkCore.Relational",
            "Microsoft.Extensions.DependencyInjection.Abstractions",
            "Microsoft.Extensions.Logging.Abstractions",
            "Pragmatic.Result",
            "Pragmatic.Ensure",
            "Pragmatic.Specification",
            "Pragmatic.Mapping",
            "Pragmatic.Mapping.EFCore",
            "Pragmatic.Validation",
            "Pragmatic.Actions"),
    ];

    private static IEnumerable<MetadataReference> ByName(params string[] names)
        => names.Select(n => GeneratorTestHelper.TryGetAssemblyReference(n)
            ?? throw new InvalidOperationException($"'{n}' does not resolve in the test process. Add the project reference, or the compilation silently loses whatever needs it."));

    private const string Entities = """
        using Pragmatic.Actions.Attributes;
        using Pragmatic.Persistence.Entity;

        namespace Contoso.Geo;

        [Boundary]
        public partial class GeoBoundary;

        [Entity]
        [BelongsTo<GeoBoundary>]
        [SoftDelete]
        public partial class Country : IEntity
        {
            [LogicKey] public string Code { get; set; } = "";
        }

        [Entity]
        [BelongsTo<GeoBoundary>]
        [Relation.ManyToOne<Country>(ToLogicKey = true)]
        public partial class Address : IEntity { }
        """;

    private const string Program = """

        public static class Program { public static void Main() { } }
        """;

    [Fact]
    public void TheConfigurationJoinsOnTheLogicKey_AndCompiles()
    {
        var result = GeneratorTestHelper.RunGeneratorAsHost<PragmaticSourceGenerator>(Entities + Program, References);

        ConfigurationOf(result, "Address").Should().Contain(".HasForeignKey(e => e.CountryCode)").And.Contain(".HasPrincipalKey(e => e.Code)");
        ConfigurationErrors(result).Should().BeEmpty();
    }

    /// <summary>The entities in a module of their own: the host rebuilds the relation from the module's metadata, the key it holds included.</summary>
    [Fact]
    public void FromAReferencedModule_TheHostJoinsOnTheLogicKey()
    {
        var module = GeneratorTestHelper.RunGeneratorAsReference<PragmaticSourceGenerator>("Contoso.Geo", "global using System.Linq;\n" + Entities, References);

        var result = GeneratorTestHelper.RunGeneratorAsHost<PragmaticSourceGenerator>(Program, [.. References, module]);

        ConfigurationOf(result, "Address").Should().Contain(".HasForeignKey(e => e.CountryCode)").And.Contain(".HasPrincipalKey(e => e.Code)");
        ConfigurationErrors(result).Should().BeEmpty();
    }

    /// <summary>The control for the refusals below: the well-formed declaration reports nothing.</summary>
    [Fact]
    public void AWellFormedRelation_ReportsNothing()
    {
        var result = GeneratorTestHelper.RunGeneratorAsHost<PragmaticSourceGenerator>(Entities + Program, References);

        GeneratorTestHelper.HasDiagnostic(result, "PRAG0657").Should().BeFalse();
    }

    [Theory]
    [InlineData("[LogicKey] public string Code { get; set; } = \"\";", "public string Code { get; set; } = \"\";", "no single [LogicKey] property")]
    [InlineData("[LogicKey] public string Code { get; set; } = \"\";", "[LogicKey] public string? Code { get; set; }", "can be null")]
    [InlineData("[Relation.ManyToOne<Country>(ToLogicKey = true)]", "[Relation.ManyToOne<Country>.WithNavigation(\"Country\", ToLogicKey = true, OnSoftDelete = DeleteBehavior.Restrict)]", "OnSoftDelete")]
    [InlineData("[SoftDelete]\npublic partial class Country", "[SoftDelete]\n[Lookup]\npublic partial class Country", "is a [Lookup]")]
    [InlineData("[Entity]\n[BelongsTo<GeoBoundary>]\n[SoftDelete]", "[Boundary]\npublic partial class OtherBoundary;\n\n[Entity]\n[BelongsTo<OtherBoundary>]\n[SoftDelete]", "another boundary")]
    [InlineData("[Relation.ManyToOne<Country>(ToLogicKey = true)]\npublic partial class Address : IEntity { }", "[Relation.ManyToOne<Address>.WithNavigation(\"Parent\", ToLogicKey = true)]\npublic partial class Address : IEntity { [LogicKey] public string Line { get; set; } = \"\"; }", "the entity itself")]
    public void AShapeTheLogicKeyCannotStandFor_IsReported(string from, string to, string reason)
    {
        var rewritten = Entities.ReplaceLineEndings("\n").Replace(from, to);
        rewritten.Should().NotBe(Entities.ReplaceLineEndings("\n"), "the fixture must have been rewritten for the case to measure anything");

        var result = GeneratorTestHelper.RunGeneratorAsHost<PragmaticSourceGenerator>(rewritten + Program, References);

        var reported = GeneratorTestHelper.GetGeneratorDiagnostics(result, "PRAG0657").Select(d => d.GetMessage()).ToList();
        reported.Should().HaveCount(1);
        reported[0].Should().Contain(reason);
    }

    /// <summary>A tenant's key is unique within the tenant, which the column does not hold; a global one is unique on its own, and is accepted.</summary>
    [Theory]
    [InlineData("[LogicKey]", true)]
    [InlineData("[LogicKey(Scope = UniquenessScope.Global)]", false)]
    public void ATenantsKey_IsReportedUnlessGlobal(string logicKey, bool reported)
    {
        var tenant = Entities.ReplaceLineEndings("\n")
            .Replace("public partial class Country : IEntity", "public partial class Country : IEntity, Pragmatic.MultiTenancy.ITenantEntity")
            .Replace("[LogicKey] public string Code", logicKey + " public string Code");

        var result = GeneratorTestHelper.RunGeneratorAsHost<PragmaticSourceGenerator>(tenant + Program, [.. References, GeneratorTestHelper.FromType<Pragmatic.MultiTenancy.ITenantEntity>()]);

        GeneratorTestHelper.GetGeneratorDiagnostics(result, "PRAG0657").Select(d => d.GetMessage()).Should()
            .HaveCount(reported ? 1 : 0, reported ? "a per-tenant key does not identify a row on its own" : "a global key does");
    }

    private static string ConfigurationOf(SourceGenRunResult result, string entity)
    {
        var sources = GeneratorTestHelper.GetGeneratedSourcesAsDictionary(result);
        var match = sources.Where(kv => kv.Key.Contains("EntityConfig.") && kv.Key.Contains($".{entity}.")).ToList();
        match.Should().HaveCount(1, $"one configuration for {entity}; generated: {string.Join(", ", sources.Keys)}");
        return match[0].Value;
    }

    private static IEnumerable<string> ConfigurationErrors(SourceGenRunResult result)
        => GeneratorTestHelper.GetCompilationErrors(result)
            .Where(d => d.Location.SourceTree?.FilePath.Contains("EntityConfig.") == true)
            .Select(d => $"{d.Id}: {d.GetMessage()}");
}
