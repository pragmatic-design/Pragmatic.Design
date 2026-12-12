using Pragmatic.Internationalization.Providers;
using Pragmatic.Internationalization.Types;
using Pragmatic.Persistence.Entity;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence.OptionSets;

/// <summary>
///     <c>[Lookup(Label = …)]</c> names the member a DTO reads as the row's label: a readable <c>string</c> or <c>LocalizedString</c>
///     property of the row. Anything else is refused on the lookup (PRAG0653), with its controls.
/// </summary>
public class ALookupLabelNamesAReadableTextTests
{
    [Theory]
    [InlineData("Level")]
    [InlineData("Missing")]
    public void ALabelThatIsNotText_IsRefused(string label)
    {
        var ids = Ids($$"""[Lookup(Label = "{{label}}")] public partial class Category { public string Name { get; set; } = ""; public int Level { get; set; } }""");

        ids.Should().Contain("PRAG0653");
    }

    [Theory]
    [InlineData("Name")]
    [InlineData("Title")]
    public void AStringOrALocalizedString_IsNotRefused(string label)
    {
        var ids = Ids($$"""[Lookup(Label = "{{label}}")] public partial class Category { public string Name { get; set; } = ""; public LocalizedString Title { get; set; } = new(); }""");

        ids.Should().NotContain("PRAG0653");
    }

    private static List<string> Ids(string source)
    {
        var result = GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(
            "using Pragmatic.Persistence.Entity;\nusing Pragmatic.Internationalization.Types;\nnamespace Probe.Catalog;\n" + source,
            GeneratorTestHelper.FromTypeAssembly(typeof(LookupAttribute)),
            GeneratorTestHelper.FromTypeAssembly(typeof(LocalizedString)),
            GeneratorTestHelper.FromTypeAssembly(typeof(ILocalizationProvider)));
        return [.. result.Diagnostics.Select(d => d.Id)];
    }
}
