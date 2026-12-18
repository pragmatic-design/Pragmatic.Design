using System.Text.Json;
using Pragmatic.Persistence.CustomFields;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Persistence.Tests.CustomFields;

/// <summary><see cref="CustomFieldOptions" /> on the wire: a definition's body binds its options, and a response writes the array the column holds.</summary>
public sealed class CustomFieldOptionsJsonConverterTests
{
    private sealed record Body(CustomFieldOptions? Options);

    [Fact]
    public void ABody_BindsTheOptions_AndWritesThemBack()
    {
        const string json = """{"Options":[{"key":"east","label":{"en":"East"},"active":true},{"key":"west","label":{"en":"West"},"active":false}]}""";

        var body = JsonSerializer.Deserialize<Body>(json)!;

        var options = body.Options!;
        options.Select(o => (o.Key, o.Active)).Should().Equal(("east", true), ("west", false));
        JsonSerializer.Deserialize<Body>(JsonSerializer.Serialize(body))!.Options.Should().Equal(options);
    }

    [Fact]
    public void AnObject_IsRefused()
    {
        var read = () => JsonSerializer.Deserialize<Body>("""{"Options":{"key":"east"}}""");

        read.Should().Throw<JsonException>();
    }
}
