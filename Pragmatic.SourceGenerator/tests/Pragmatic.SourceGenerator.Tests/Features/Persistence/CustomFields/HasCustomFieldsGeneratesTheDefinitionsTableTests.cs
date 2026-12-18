using System.Linq;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence.CustomFields;

/// <summary>
///     <c>[HasCustomFields]</c> on an EF Core entity: the entity holds its values, and its boundary gets one definitions table, its configuration,
///     and the source its saves read, registered for the entity.
/// </summary>
/// <remarks>
///     That it compiles, and what the saves refuse, is proved on the Showcase host, on EF Core and the Sql engine; this pins what the generator
///     writes.
/// </remarks>
public class HasCustomFieldsGeneratesTheDefinitionsTableTests
{
    private static readonly MetadataReference[] References =
    [
        GeneratorTestHelper.FromType<Pragmatic.Persistence.Entity.IEntity>(),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.Entity.EntityAttribute>(),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.CustomFields.HasCustomFieldsAttribute>(),
        GeneratorTestHelper.FromType<Pragmatic.Identity.ICurrentUser>(),
        GeneratorTestHelper.FromType<Pragmatic.Actions.Attributes.BoundaryAttribute>(),
        GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Actions.Mutation.Mutation<>)),
        GeneratorTestHelper.FromType<Pragmatic.Result.IError>(),
        GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Result.Result<,>)),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.EFCore.PragmaticDbContextAttribute>(),
        GeneratorTestHelper.FromType<Pragmatic.Internationalization.Types.LocalizedString>(),
    ];

    private const string Source = """
        using Pragmatic.Actions.Attributes;
        using Pragmatic.Persistence.CustomFields;
        using Pragmatic.Persistence.Entity;

        namespace Shop
        {
            [Boundary]
            public partial class ShopBoundary;
        }

        namespace Shop.Entities
        {
            [Entity]
            [HasCustomFields]
            public partial class Customer : IEntity
            {
                public string Name { get; set; } = "";
            }

            [Entity]
            [HasCustomFields]
            public partial class Supplier : IEntity
            {
                public string Name { get; set; } = "";
            }
        }
        """;

    [Fact]
    public void TheBoundary_GetsOneTable_ItsConfiguration_AndTheSource()
    {
        var result = GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(Source, References);
        var sources = GeneratorTestHelper.GetGeneratedSourcesAsDictionary(result);

        sources.Keys.Where(k => k.Contains("ShopCustomFieldDefinition.Entity")).Should().ContainSingle();
        sources.Keys.Where(k => k.Contains("ShopCustomFieldDefinition") && k.StartsWith("EntityConfig.")).Should().ContainSingle();
        var source = sources.Single(p => p.Key.Contains("ShopCustomFieldSource")).Value;
        source.Should().Contain("CustomFieldSources.Register(typeof(global::Shop.Entities.Customer)");
        source.Should().Contain("CustomFieldSources.Register(typeof(global::Shop.Entities.Supplier)");
    }

    [Fact]
    public void TheEntity_HoldsItsValues()
    {
        var result = GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(Source, References);
        var sources = GeneratorTestHelper.GetGeneratedSourcesAsDictionary(result);

        sources.Where(p => p.Key.Contains("Customer")).Select(p => p.Value)
            .Should().Contain(s => s.Contains("CustomFieldValues CustomFields { get; set; } = new();"));
    }
}
