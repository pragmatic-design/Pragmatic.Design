using System.Linq;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence.DisplayNames;

/// <summary>
///     <c>[HasDisplayName]</c>'s pattern and <c>[ClassifiedBy]</c> are checked when the entity compiles: a token deeper than the direct parent's
///     member or the direct children's count (PRAG0752), a token the entity does not have or a pattern that does not parse (PRAG0753), a
///     classifier the entity does not have (PRAG0754).
/// </summary>
/// <remarks>
///     What the names hold is proved on the Showcase host, on EF Core and the Sql engine; this pins what the generator refuses, and that a
///     refused entity gets no statements.
/// </remarks>
public class HasDisplayNameDiagnosticsTests
{
    private static readonly MetadataReference[] References =
    [
        GeneratorTestHelper.FromType<Pragmatic.Persistence.Entity.IEntity>(),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.Entity.EntityAttribute>(),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.DisplayNames.HasDisplayNameAttribute>(),
        GeneratorTestHelper.FromType<Pragmatic.Identity.ICurrentUser>(),
        GeneratorTestHelper.FromType<Pragmatic.Actions.Attributes.BoundaryAttribute>(),
        GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Actions.Mutation.Mutation<>)),
        GeneratorTestHelper.FromType<Pragmatic.Result.IError>(),
        GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Result.Result<,>)),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.EFCore.PragmaticDbContextAttribute>(),
        GeneratorTestHelper.FromType<Pragmatic.Internationalization.Types.LocalizedString>(),
    ];

    private static string Source(string pattern, string classifier = "\"RegionId\"") => $$"""
        using System;
        using Pragmatic.Actions.Attributes;
        using Pragmatic.Persistence.DisplayNames;
        using Pragmatic.Persistence.Entity;

        namespace Shop
        {
            [Boundary]
            public partial class ShopBoundary;
        }

        namespace Shop.Entities
        {
            [Entity]
            [Relation.ManyToOne<Region>]
            public partial class Customer : IEntity
            {
                public string Name { get; set; } = "";
            }

            [Entity]
            public partial class Region : IEntity
            {
                public string Code { get; set; } = "";
            }

            [Entity]
            [HasDisplayName("{{pattern}}")]
            [ClassifiedBy({{classifier}})]
            [Relation.ManyToOne<Customer>]
            [Relation.OneToMany<Line>]
            public partial class Order : IEntity
            {
                public string Code { get; set; } = "";
                public Guid? RegionId { get; set; }
            }

            [Entity]
            public partial class Line : IEntity
            {
                public int Quantity { get; set; }
            }
        }
        """;

    private static string[] Diagnostics(string pattern, string classifier = "\"RegionId\"")
    {
        var result = GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(Source(pattern, classifier), References);
        return GeneratorTestHelper.GetGeneratorDiagnostics(result, "PRAG075").Select(d => d.Id).ToArray();
    }

    private static bool HasStatements(string pattern)
    {
        var result = GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(Source(pattern), References);
        return GeneratorTestHelper.GetGeneratedSourcesAsDictionary(result).Keys.Any(k => k.Contains("ShopDisplayNames"));
    }

    [Fact]
    public void ATokenOnTheParentsMember_AndOnTheChildrensCount_IsAccepted()
    {
        Diagnostics("@Code @Customer.Name #@Lines.Count").Should().BeEmpty();
        HasStatements("@Code @Customer.Name #@Lines.Count").Should().BeTrue("the control: an accepted pattern gets its statements");
    }

    [Fact]
    public void ATokenThroughTheParentsParent_IsRefused()
        => Diagnostics("@Code @Customer.Region.Code").Should().Equal("PRAG0752");

    [Fact]
    public void ATokenThroughAThirdSegment_IsRefused()
        => Diagnostics("@Customer.Name.Length").Should().Equal("PRAG0752");

    [Fact]
    public void ATokenTheEntityDoesNotHave_IsRefused()
        => Diagnostics("@Code @Nickname").Should().Equal("PRAG0753");

    [Fact]
    public void AChildsMember_OtherThanItsCount_IsRefused()
        => Diagnostics("@Lines.Quantity").Should().Equal("PRAG0753");

    [Fact]
    public void APatternThatDoesNotParse_IsRefused()
        => Diagnostics("@Code @{CustomFields.open").Should().Equal("PRAG0753");

    [Fact]
    public void AClassifierTheEntityDoesNotHave_IsRefused()
        => Diagnostics("@Code", "\"Kind\"").Should().Equal("PRAG0754");

    [Fact]
    public void ARefusedEntity_GetsNoStatements()
        => HasStatements("@Customer.Region.Code").Should().BeFalse();
}
