using System.Linq;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     <c>[Associates&lt;TParent, TChild&gt;]</c> (#1140) at build: the link's columns, <c>IAssociation</c> and the rule the save judges by are
///     generated and compile, and a declaration the save could not honour is reported (PRAG0755–PRAG0757), each with its control.
/// </summary>
/// <remarks>What a save refuses is proved on the Showcase host; these pin the generated shape and the decisions taken at compile time.</remarks>
public class AnAssociationIsGeneratedAndCheckedTests
{
    private static readonly MetadataReference[] References =
    [
        GeneratorTestHelper.FromType<Pragmatic.Persistence.Entity.IEntity>(),
        GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Persistence.Associations.AssociatesAttribute<,>)),
        GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Specification.Spec<>)),
        GeneratorTestHelper.FromType<Pragmatic.Actions.Attributes.BoundaryAttribute>(),
        GeneratorTestHelper.FromType<Pragmatic.Result.IError>(),
        GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Result.Result<,>)),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.EFCore.PragmaticDbContextAttribute>(),
    ];

    private const string Sides = """
        [Entity]
        public partial class Customer : IEntity { public string Name { get; set; } = ""; }

        [Entity]
        public partial class Document : IEntity { public string Title { get; set; } = ""; }

        public enum LinkRole { Owner, Reader }
        """;

    private static string Source(string association, string sides = Sides) => $$"""
        using System;
        using Pragmatic.Actions.Attributes;
        using Pragmatic.Persistence.Associations;
        using Pragmatic.Persistence.Entity;

        namespace Shop
        {
            [Boundary]
            public partial class ShopBoundary;
        }

        namespace Shop.Entities
        {
            {{sides}}

            {{association}}
        }
        """;

    private const string ATemporalLinkWithARole = """
        [Entity]
        [Associates<Customer, Document>(OnChildDeleted = AssociationDelete.Cascade)]
        [Associates<Document, Document>]
        public partial class Link : IEntity, ITemporalRelation
        {
            [AssociationRole]
            public LinkRole Role { get; set; }

            public DateTimeOffset ValidFrom { get; set; }
            public DateTimeOffset? ValidTo { get; set; }
        }
        """;

    private static SourceGenRunResult Run(string association, string sides = Sides)
        => GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(Source(association, sides), References);

    private static Diagnostic[] Reported(string association, string id, string sides = Sides)
        => GeneratorTestHelper.GetGeneratorDiagnostics(Run(association, sides), id).ToArray();

    /// <summary>
    ///     The errors in one generated file. The compilation as a whole lacks EF Core and the DI abstractions the repositories name, which this
    ///     test does not reference: the file under test compiles against what it needs, or names it here.
    /// </summary>
    private static string[] ErrorsIn(SourceGenRunResult result, string hint)
        => GeneratorTestHelper.GetCompilationErrors(result)
            .Where(d => d.Location.SourceTree?.FilePath.Contains(hint) == true)
            .Select(static d => d.ToString())
            .ToArray();

    [Fact]
    public void ATemporalLinkWithARole_GeneratesItsColumnsRuleAndOverlap_AndCompiles()
    {
        var result = Run(ATemporalLinkWithARole);

        ErrorsIn(result, "Link.Association").Should().BeEmpty();
        var generated = GeneratorTestHelper.GetGeneratedSource(result, "Link.Association");
        generated.Should().Contain("global::Pragmatic.Persistence.Associations.IAssociation");
        generated.Should().Contain("public global::System.Guid ParentId { get; set; }");
        generated.Should().Contain("IAssociation.AssociationRole => Role;");
        generated.Should().Contain("e.Role == role");
        generated.Should().Contain("new global::Pragmatic.Persistence.Associations.AssociationPair(\"Customer\", typeof(global::Shop.Entities.Customer), \"Document\"");
        generated.Should().Contain("(global::Pragmatic.Persistence.Associations.AssociationDelete)0, (global::Pragmatic.Persistence.Associations.AssociationDelete)1");
        generated.Should().Contain("__AssociationOverlapsAsync(store,");
    }

    /// <summary>Without a period there is no overlap to judge: the rule carries none.</summary>
    [Fact]
    public void ALinkWithoutAPeriod_RegistersNoOverlap_AndCompiles()
    {
        var result = Run("""
            [Entity]
            [Associates<Customer, Document>]
            public partial class Link : IEntity;
            """);

        ErrorsIn(result, "Link.Association").Should().BeEmpty();
        var generated = GeneratorTestHelper.GetGeneratedSource(result, "Link.Association");
        generated.Should().NotContain("__AssociationOverlapping");
        generated.Should().Contain("IAssociation.AssociationRole => null;");
    }

    [Fact]
    public void ASideThatIsNotAnEntity_IsReported()
    {
        var reported = Reported("""
            public class Plain { }

            [Entity]
            [Associates<Customer, Plain>]
            public partial class Link : IEntity;
            """, "PRAG0755");

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("Shop.Entities.Plain");
    }

    [Fact]
    public void TwoSidesStoredUnderOneName_AreReported()
    {
        var reported = Reported("""
            [Entity]
            [Associates<Customer, Document>]
            [Associates<Customer, Archive.Document>]
            public partial class Link : IEntity;
            }

            namespace Shop.Entities.Archive
            {
                [Entity]
                public partial class Document : IEntity;
            """, "PRAG0756");

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("'Document'");
    }

    [Fact]
    public void TwoRoles_AreReported()
    {
        var reported = Reported("""
            [Entity]
            [Associates<Customer, Document>]
            public partial class Link : IEntity
            {
                [AssociationRole] public LinkRole Role { get; set; }
                [AssociationRole] public LinkRole Other { get; set; }
            }
            """, "PRAG0757");

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("'Role', 'Other'");
    }

    /// <summary>The control for all three: a well-formed declaration reports none of them.</summary>
    [Fact]
    public void AWellFormedAssociation_ReportsNothing()
    {
        var result = Run(ATemporalLinkWithARole);

        foreach (var id in new[] { "PRAG0755", "PRAG0756", "PRAG0757" })
            GeneratorTestHelper.GetGeneratorDiagnostics(result, id).Should().BeEmpty();
    }
}
