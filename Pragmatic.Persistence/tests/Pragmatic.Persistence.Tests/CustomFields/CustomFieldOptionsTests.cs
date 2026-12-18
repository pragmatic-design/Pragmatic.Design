using Pragmatic.Internationalization.Types;
using Pragmatic.Persistence.CustomFields;
using Pragmatic.Persistence.OptionSets;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Persistence.Tests.CustomFields;

/// <summary><see cref="CustomFieldOptions" />: the column a choice field's own options are stored in.</summary>
public sealed class CustomFieldOptionsTests
{
    [Fact]
    public void TheColumn_RoundTrips_InOrder_WithLabelsAndState()
    {
        CustomFieldOptions options =
        [
            new Option("gold", LocalizedString.From(("en", "Gold"), ("it", "Oro")), true),
            new Option("tin", LocalizedString.From(("en", "Tin")), false),
        ];

        var json = options.ToJson();

        json.Should().Be("""[{"key":"gold","label":{"en":"Gold","it":"Oro"},"active":true},{"key":"tin","label":{"en":"Tin"},"active":false}]""");
        var read = CustomFieldOptions.Parse(json);
        read.Should().Be(options);
        read.Select(o => o.Key).Should().BeEquivalentTo(["gold", "tin"]);
        read[1].Active.Should().BeFalse();
        read[0].Label.ToJson().Should().Be("""{"en":"Gold","it":"Oro"}""");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("[]")]
    public void NoColumn_IsNoOptions(string? json) => CustomFieldOptions.Parse(json).Count.Should().Be(0);

    [Fact]
    public void AnOptionWithoutAState_IsActive()
        => CustomFieldOptions.Parse("""[{"key":"gold","label":{"en":"Gold"}}]""")[0].Active.Should().BeTrue();
}
