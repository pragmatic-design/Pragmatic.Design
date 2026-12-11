using Pragmatic.SourceGen.Testing;
using Pragmatic.SourceGenerator;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Actions.Tests.Generator;

/// <summary>
///     A <c>[Lookup]</c> row that names the member saying whether it may still be chosen (<c>[Lookup(Active = …)]</c>): a mutation
///     that sets a reference to an inactive row is refused, as an inactive option of an enum is (#1134).
/// </summary>
/// <remarks>
///     What these prove is the shape: the check is emitted where the write chooses the row, and nowhere else. That it refuses is proven
///     on the host, by <c>AnInactiveCategoryIsNotChosenTests</c> in the Showcase suites.
/// </remarks>
public class AnInactiveLookupRowIsNotChosenTests : ActionsGeneratorTestBase
{
    private static string Source(string lookup) => $$"""
        using System;
        using Pragmatic.Actions.Mutation;
        using Pragmatic.Persistence.Entity;

        namespace TestApp.Catalog;

        [Entity]
        {{lookup}}
        public partial class Category : IEntity
        {
            public string Name { get; private set; } = "";
            public bool IsActive { get; private set; } = true;
        }

        [Entity]
        [Relation.ManyToOne<Category>(Required = false)]
        public partial class Listing : IEntity
        {
            public string Title { get; private set; } = "";
        }

        [Mutation(Mode = MutationMode.Create)]
        public partial class CreateListingMutation : Mutation<Listing>
        {
            public required string Title { get; init; }
            public Guid? CategoryId { get; init; }
        }
        """;

    private static SourceGenRunResult Run(string lookup)
        => GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(
            Source(lookup),
            GetActionsAndEntityReferences()
                .Append(GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Validation.Types.ValidationError)))
                .ToArray());

    [Fact]
    public void AReferenceToAnInactiveRow_IsRefusedWhereTheWriteChoosesIt()
    {
        var result = Run("[Lookup(Active = nameof(Category.IsActive))]");

        var apply = GetGeneratedSource(result, "CreateListingMutation.ApplyToEntity")!;
        apply.Should().Contain("global::Pragmatic.Persistence.Entity.LookupResolver.TryGet<global::TestApp.Catalog.Category, global::System.Guid>(");
        apply.Should().Contain("!__rowCategoryId!.IsActive", "an inactive row is refused");
        apply.Should().Contain("entity.CategoryId != __chosenCategoryId", "a row the entity already holds is kept, not chosen");
        apply.Should().Contain("\"validation.option.inactive\"");
        GetGeneratedSource(result, "CreateListingMutation.MutationInvoker")!.Should().Contain("mutation.RefusedOptions()");
        GetCompilationErrors(result).Where(d => d.GetMessage().Contains("CreateListingMutation")).Should().BeEmpty();
    }

    [Fact]
    public void ALookupThatNamesNoActiveMember_IsNotChecked()
    {
        var result = Run("[Lookup]");

        var apply = GetGeneratedSource(result, "CreateListingMutation.ApplyToEntity")!;
        apply.Should().NotContain("LookupResolver", "a lookup without an Active member has no row a write could not choose");
        HasDiagnostic(result, "PRAG0647").Should().BeFalse();
    }

    [Theory]
    [InlineData("[Lookup(Active = \"Missing\")]", "no member")]
    [InlineData("[Lookup(Active = nameof(Category.Name))]", "a string")]
    public void AnActiveMemberThatIsNotABool_IsReported(string lookup, string because)
    {
        var result = Run(lookup);

        GeneratorTestHelper.GetGeneratorDiagnostics(result, "PRAG0647").Should().ContainSingle(because);
        GetGeneratedSource(result, "CreateListingMutation.ApplyToEntity")!.Should().NotContain("LookupResolver");
    }
}
