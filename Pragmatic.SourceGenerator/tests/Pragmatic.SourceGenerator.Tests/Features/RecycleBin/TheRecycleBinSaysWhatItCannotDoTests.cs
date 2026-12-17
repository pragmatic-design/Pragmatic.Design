using System.Linq;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.RecycleBin;

/// <summary>
///     <c>[RecycleBin]</c> reports at build what it cannot do: an entity it lists and cannot restore (PRAG2613), and a bin that cannot apply
///     at all (PRAG2614). Each with its control, where the same source with the cause taken away is silent.
/// </summary>
/// <remarks>
///     What the bin does, listing, restoring and purging, is proved on the Showcase host (<c>RecycleBinTests</c>, <c>RecycleBinPurgeTests</c>);
///     these pin the decisions taken at compile time, which no request can reach.
/// </remarks>
public class TheRecycleBinSaysWhatItCannotDoTests
{
    private static readonly MetadataReference[] References =
    [
        GeneratorTestHelper.FromType<Pragmatic.Persistence.Entity.IEntity>(),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.Entity.ResourceAttribute>(),
        GeneratorTestHelper.FromType<Pragmatic.Actions.Attributes.BoundaryAttribute>(),
        GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Actions.Mutation.Mutation<>)),
        GeneratorTestHelper.FromType<Pragmatic.Result.IError>(),
        GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Result.Result<,>)),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.EFCore.PragmaticDbContextAttribute>(),
    ];

    private static readonly MetadataReference[] WithJobs = [.. References, GeneratorTestHelper.FromType<Pragmatic.Jobs.IJob>()];

    private static string Source(string bin, string entities) => $$"""
        using System;
        using Pragmatic.Actions.Attributes;
        using Pragmatic.Persistence.Entity;

        namespace Shop
        {
            [Boundary]
            {{bin}}
            public partial class ShopBoundary;
        }

        namespace Shop.Entities
        {
            {{entities}}
        }
        """;

    private const string RestorableTemplate = """
        [Entity]
        [SoftDelete]
        [Resource("templates", Capabilities = ResourceCapabilities.Restore)]
        public partial class Template : IEntity
        {
            public string Name { get; private set; } = "";
        }
        """;

    private const string UnrestorableNote = """
        [Entity]
        [SoftDelete]
        public partial class Note : IEntity
        {
            public string Text { get; private set; } = "";
        }
        """;

    private static Diagnostic[] Reported(SourceGenRunResult result, string id)
        => GeneratorTestHelper.GetGeneratorDiagnostics(result, id).ToArray();

    [Fact]
    public void AnEntityTheBinCannotRestore_IsNamed()
    {
        var result = GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(
            Source("[RecycleBin]", RestorableTemplate + UnrestorableNote), References);

        var reported = Reported(result, "PRAG2613");

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("'Note'");
        reported[0].Severity.Should().Be(DiagnosticSeverity.Warning);
    }

    /// <summary>The control: every entity of the bin has a restore, and nothing is reported.</summary>
    [Fact]
    public void EveryEntityRestorable_NothingIsReported()
        => Reported(GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(Source("[RecycleBin]", RestorableTemplate), References), "PRAG2613")
            .Should().BeEmpty();

    /// <summary>
    ///     The join entity of a many-to-many is a link between two rows, not a row someone deletes and looks for: the bin does not list it,
    ///     and does not ask for its restore.
    /// </summary>
    [Fact]
    public void AJoinEntity_IsNotListedNorReported()
    {
        const string entities = RestorableTemplate + """
            [Entity]
            [SoftDelete]
            [Resource("tags", Capabilities = ResourceCapabilities.Restore)]
            [Relation.ManyToMany<Template, TemplateTag>.WithNavigation("Templates")]
            public partial class Tag : IEntity
            {
                public string Label { get; private set; } = "";
            }

            [Entity]
            [SoftDelete]
            [Relation.ManyToOne<Tag>]
            [Relation.ManyToOne<Template>]
            public partial class TemplateTag : IEntity
            {
            }
            """;

        var result = GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(Source("[RecycleBin]", entities), References);

        Reported(result, "PRAG2613").Should().BeEmpty();
        var list = GeneratorTestHelper.GetGeneratedSourcesAsDictionary(result).Single(kv => kv.Key.Contains("ListShopRecycleBinAction.Action.g")).Value;
        list.Should().Contain("Type = \"Tag\"", "the control: the bin lists the entities either side of the link");
        list.Should().NotContain("Type = \"TemplateTag\"");
    }

    [Fact]
    public void ABinOffTheBoundary_IsReported()
    {
        const string source = """
            using Pragmatic.Persistence.Entity;

            namespace Shop
            {
                [RecycleBin]
                public partial class NotABoundary;
            }
            """;

        var reported = Reported(GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(source, References), "PRAG2614");

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("NotABoundary");
    }

    [Fact]
    public void APurgeWithoutJobs_IsReported_AndNoJobIsWritten()
    {
        var result = GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(
            Source("[RecycleBin(RetentionDays = 30)]", RestorableTemplate), References);

        Reported(result, "PRAG2614").Should().ContainSingle();
        GeneratorTestHelper.GetGeneratedSourcesAsDictionary(result).Keys.Should().NotContain(k => k.Contains("PurgeShopRecycleBinJob"));
    }

    /// <summary>The control: with Pragmatic.Jobs referenced, the purge is written and nothing is reported.</summary>
    [Fact]
    public void APurgeWithJobs_IsWritten()
    {
        var result = GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(
            Source("[RecycleBin(RetentionDays = 30)]", RestorableTemplate), WithJobs);

        Reported(result, "PRAG2614").Should().BeEmpty();
        GeneratorTestHelper.GetGeneratedSourcesAsDictionary(result).Keys.Should().Contain(k => k.Contains("PurgeShopRecycleBinJob"));
    }

    /// <summary>No retention asks for no purge: without Jobs there is nothing to report, and nothing to write.</summary>
    [Fact]
    public void NoRetention_AsksForNoPurge()
    {
        var result = GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(Source("[RecycleBin]", RestorableTemplate), References);

        Reported(result, "PRAG2614").Should().BeEmpty();
        GeneratorTestHelper.GetGeneratedSourcesAsDictionary(result).Keys.Should().NotContain(k => k.Contains("PurgeShopRecycleBinJob"));
    }
}
