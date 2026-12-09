using Pragmatic.Internationalization.Providers;
using Pragmatic.Persistence.OptionSets;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence.OptionSets;

/// <summary>
///     What an option set cannot store is refused on the enum, with no <c>{Enum}Options</c> written: two values with one key
///     (PRAG0643), a <c>[Flags]</c> enum, whose combinations have no key (PRAG0644), and an enum inside a type, beside which
///     the class cannot sit (PRAG0645). The duplicate key with its control.
/// </summary>
public class AnOptionSetRefusesWhatItCannotStoreTests
{
    [Fact]
    public void TwoValuesWithOneKey_AreRefused()
    {
        var ids = Ids("""
            [Pragmatic.Persistence.OptionSets.OptionSet]
            public enum Color { Red, [Pragmatic.Persistence.OptionSets.Option("red")] Crimson }
            """);

        ids.Should().Contain("PRAG0643");
    }

    [Fact]
    public void DistinctKeys_AreNotRefused()
    {
        var ids = Ids("""
            [Pragmatic.Persistence.OptionSets.OptionSet]
            public enum Color { Red, [Pragmatic.Persistence.OptionSets.Option("crimson")] Crimson }
            """);

        ids.Should().NotContain("PRAG0643");
    }

    [Fact]
    public void AFlagsEnum_IsRefused()
    {
        var ids = Ids("""
            [Pragmatic.Persistence.OptionSets.OptionSet, System.Flags]
            public enum Access { None = 0, Read = 1, Write = 2 }
            """);

        ids.Should().Contain("PRAG0644");
    }

    [Fact]
    public void AnEnumDeclaredInAType_IsRefused()
    {
        var ids = Ids("""
            public static class Palette
            {
                [Pragmatic.Persistence.OptionSets.OptionSet]
                public enum Color { Red, Green }
            }
            """);

        ids.Should().Contain("PRAG0645");
    }

    private static List<string> Ids(string source)
    {
        var result = GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(
            "namespace Probe.Palette;\n" + source,
            GeneratorTestHelper.FromTypeAssembly(typeof(OptionSetAttribute)),
            GeneratorTestHelper.FromTypeAssembly(typeof(ILocalizationProvider)));
        return [.. result.Diagnostics.Select(d => d.Id)];
    }
}
