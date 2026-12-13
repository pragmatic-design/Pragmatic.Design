using System.Linq;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Traits;

/// <summary>
///     A trait on a class whose author wrote <c>[Entity]</c> and not <c>: IEntity</c>. The generator does not add the
///     interface, so the class is no entity to the generated code: it is PRAG0605, and the trait stands down with the
///     rest of its generation, so that error is the only one.
/// </summary>
/// <remarks>
///     Every other trait test writes <c>: IEntity</c> by hand, which is why this case needs its own. Before PRAG0605
///     the trait was generated here, and its actions failed to compile on the parent's missing <c>PersistenceId</c>.
/// </remarks>
public class ATraitOnAnEntityWithoutIEntityTests
{
    private static string Source(string trait, bool writesIEntity) => $$"""
        using Pragmatic.Persistence.Entity;
        using Pragmatic.Persistence.EFCore;

        namespace Catalog.Products
        {
            public sealed class CatalogBoundary { }

            [Entity]
            [Pragmatic.Persistence.Entity.BelongsTo<CatalogBoundary>]
            [Resource("products")]
            [{{trait}}]
            public partial class Product{{(writesIEntity ? " : IEntity" : "")}}
            {
                public string Name { get; set; } = string.Empty;
                {{(writesIEntity ? "public System.Guid PersistenceId { get; set; }" : "")}}
            }

            [PragmaticDbContext("Catalog")]
            public partial class CatalogDbContext { }
        }
        """;

    [Theory]
    [InlineData("Pragmatic.Comments.HasComments", "ProductComment")]
    [InlineData("Pragmatic.Tags.HasTags", "ProductTag")]
    [InlineData("Pragmatic.Notes.HasNotes", "ProductNote")]
    [InlineData("Pragmatic.Attachments.HasAttachments", "ProductAttachment")]
    public void Generate_TraitOnEntityWithoutIEntity_IsReportedOnceAndGeneratesNoTrait(string trait, string generatedType)
    {
        var (sources, diagnostics) = TraitCompilationHarness.Generate(Source(trait, writesIEntity: false));

        diagnostics.Select(d => d.Id).Should().Contain("PRAG0605");
        diagnostics.Select(d => d.Id).Should().NotContain("PRAG2600",
            "the class is marked [Entity]: saying it is no entity would contradict the one line PRAG0605 asks for");
        sources.Keys.Should().NotContain(k => k.Contains(generatedType),
            $"the {trait} trait hangs off an entity that is not generated");
    }

    /// <summary>The control: the same entity with <c>: IEntity</c> written, which generates the trait.</summary>
    [Theory]
    [InlineData("Pragmatic.Comments.HasComments", "ProductComment")]
    [InlineData("Pragmatic.Tags.HasTags", "ProductTag")]
    [InlineData("Pragmatic.Notes.HasNotes", "ProductNote")]
    [InlineData("Pragmatic.Attachments.HasAttachments", "ProductAttachment")]
    public void Generate_TraitOnEntityWithIEntity_GeneratesTheTrait(string trait, string generatedType)
    {
        var (sources, _) = TraitCompilationHarness.Generate(Source(trait, writesIEntity: true));

        sources.Keys.Should().Contain(k => k.Contains(generatedType));
    }
}
