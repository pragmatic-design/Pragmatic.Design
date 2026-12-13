using Microsoft.CodeAnalysis;
using Pragmatic.SourceGenerator.Tests.Features.Traits;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     PRAG0605 — <c>[Entity]</c> on a class that does not implement <c>IEntity</c>.
/// </summary>
/// <remarks>
///     The generated code assumes the interface, so without the diagnostic the author's first entity failed to
///     compile in files they never wrote, with nothing at the attribute to say what was missing. The runs compile
///     with a consumer's full reference set, so an error in a generated file is one a real build would show.
/// </remarks>
public class EntityWithoutIEntityTests
{
    private static string Source(bool writesIEntity) => $$"""
        using Pragmatic.Persistence.Entity;
        using Pragmatic.Persistence.EFCore;

        namespace Catalog.Products
        {
            public sealed class CatalogBoundary { }

            [Entity]
            [Pragmatic.Persistence.Entity.BelongsTo<CatalogBoundary>]
            public partial class Product{{(writesIEntity ? " : IEntity" : "")}}
            {
                public string Name { get; private set; } = string.Empty;
            }

            [PragmaticDbContext("Catalog")]
            public partial class CatalogDbContext { }
        }
        """;

    private static bool IsGenerated(string path) => path.EndsWith(".g.cs", System.StringComparison.Ordinal);

    [Fact]
    public void AnEntityWithoutIEntity_IsReportedAtTheAttribute_AndNothingFailsInGeneratedCode()
    {
        var source = Source(writesIEntity: false);
        var (_, diagnostics) = TraitCompilationHarness.Generate(source);

        var reported = diagnostics.Where(d => d.Id == "PRAG0605").ToList();
        reported.Should().HaveCount(1);
        reported[0].Severity.Should().Be(DiagnosticSeverity.Error);
        reported[0].GetMessage().Should().Contain("'Product'");
        reported[0].GetMessage().Should().Contain(": IEntity");

        // Where the author can act on it: the attribute in their own file.
        var location = reported[0].Location;
        location.GetLineSpan().Path.Should().Be("TestSource.cs");
        source.Substring(location.SourceSpan.Start, location.SourceSpan.Length).Should().Be("Entity");

        var (inGenerated, _) = TraitCompilationHarness.CompileAndSplitErrors(source, IsGenerated);
        inGenerated.Should().BeEmpty(
            "one error at the attribute, not a cascade in files the author never opened:\n"
            + TraitCompilationHarness.FormatErrors(inGenerated));
    }

    /// <summary>
    ///     A trait on such a class adds no error of its own: its children name the parent, so they would fail where
    ///     the persistence code no longer does.
    /// </summary>
    [Theory]
    [InlineData("Pragmatic.Comments.HasComments")]
    [InlineData("Pragmatic.Tags.HasTags")]
    [InlineData("Pragmatic.Notes.HasNotes")]
    [InlineData("Pragmatic.Attachments.HasAttachments")]
    public void ATraitOnAnEntityWithoutIEntity_AddsNoErrorInGeneratedCode(string trait)
    {
        var source = Source(writesIEntity: false)
            .Replace("[Entity]", $"[Entity]\n    [Resource(\"products\")]\n    [{trait}]", System.StringComparison.Ordinal);

        var (_, diagnostics) = TraitCompilationHarness.Generate(source);
        diagnostics.Where(d => d.Id == "PRAG0605").Should().HaveCount(1);

        var (inGenerated, _) = TraitCompilationHarness.CompileAndSplitErrors(source, IsGenerated);
        inGenerated.Should().BeEmpty(TraitCompilationHarness.FormatErrors(inGenerated));
    }

    /// <summary>The control: the same class with <c>: IEntity</c> is an entity, and generates without an error.</summary>
    [Fact]
    public void AnEntityThatImplementsIEntity_IsNotReported_AndGenerates()
    {
        var source = Source(writesIEntity: true);
        var (sources, diagnostics) = TraitCompilationHarness.Generate(source);

        diagnostics.Where(d => d.Id == "PRAG0605").Should().BeEmpty();
        sources.Keys.Should().Contain(k => k.Contains("Product"), "the entity is generated for");

        var (inGenerated, _) = TraitCompilationHarness.CompileAndSplitErrors(source, IsGenerated);
        inGenerated.Should().BeEmpty(TraitCompilationHarness.FormatErrors(inGenerated));
    }
}
