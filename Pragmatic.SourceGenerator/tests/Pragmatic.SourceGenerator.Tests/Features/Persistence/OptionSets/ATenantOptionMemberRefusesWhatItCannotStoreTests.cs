using Pragmatic.Internationalization.Providers;
using Pragmatic.Persistence.OptionSets;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence.OptionSets;

/// <summary>
///     What a <c>[TenantOptions]</c> member cannot be is refused on the member: one that is not a string, since the key is one
///     (PRAG0648), and a set name the table's column cannot hold (PRAG0649). Each with its control.
/// </summary>
public class ATenantOptionMemberRefusesWhatItCannotStoreTests
{
    [Fact]
    public void AMemberThatIsNotAString_IsRefused()
    {
        var ids = Ids("""public partial class Customer { [TenantOptions("segment")] public int Segment { get; set; } }""");

        ids.Should().Contain("PRAG0648");
    }

    [Fact]
    public void AStringMember_IsNotRefused()
    {
        var ids = Ids("""public partial class Customer { [TenantOptions("segment")] public string? Segment { get; set; } }""");

        ids.Should().NotContain("PRAG0648");
        ids.Should().NotContain("PRAG0649");
    }

    [Theory]
    [InlineData("")]
    [InlineData("a-set-name-that-goes-on-for-sixty-five-characters-and-no-column!!")]
    public void ASetTheColumnCannotHold_IsRefused(string set)
    {
        var ids = Ids($$"""public partial class Customer { [TenantOptions("{{set}}")] public string? Segment { get; set; } }""");

        ids.Should().Contain("PRAG0649");
    }

    private static List<string> Ids(string source)
    {
        var result = GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(
            "using Pragmatic.Persistence.OptionSets;\nnamespace Probe.Customers;\n" + source,
            GeneratorTestHelper.FromTypeAssembly(typeof(TenantOptionsAttribute)),
            GeneratorTestHelper.FromTypeAssembly(typeof(ILocalizationProvider)));
        return [.. result.Diagnostics.Select(d => d.Id)];
    }
}
