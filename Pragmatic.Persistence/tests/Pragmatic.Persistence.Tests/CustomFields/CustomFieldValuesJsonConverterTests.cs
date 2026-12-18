using System.Text.Json;
using Pragmatic.Persistence.CustomFields;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Persistence.Tests.CustomFields;

/// <summary><see cref="CustomFieldValues" /> on the wire: a request body binds to it, and a response writes the object the column holds.</summary>
public sealed class CustomFieldValuesJsonConverterTests
{
    private sealed record Body(string Name, CustomFieldValues? CustomFields);

    [Fact]
    public void ABody_BindsTheValues_AndWritesThemBack()
    {
        var body = JsonSerializer.Deserialize<Body>("""{"Name":"x","CustomFields":{"floor":3,"wing":"east","lift":true}}""")!;

        body.CustomFields!.Count.Should().Be(3);
        body.CustomFields["floor"].GetInt32().Should().Be(3);
        JsonSerializer.Serialize(body).Should().Be("""{"Name":"x","CustomFields":{"floor":3,"lift":true,"wing":"east"}}""");
    }

    [Fact]
    public void ANullValue_IsNoValue()
        => JsonSerializer.Deserialize<Body>("""{"Name":"x","CustomFields":{"floor":null,"wing":"east"}}""")!.CustomFields!.ContainsKey("floor").Should().BeFalse();

    /// <summary>A body that sends null sends nothing: the mutation leaves the row's values as they are.</summary>
    [Fact]
    public void ANullObject_IsNotSent()
        => JsonSerializer.Deserialize<Body>("""{"Name":"x","CustomFields":null}""")!.CustomFields.Should().BeNull();

    [Fact]
    public void AnArray_IsRefused()
    {
        var read = () => JsonSerializer.Deserialize<Body>("""{"Name":"x","CustomFields":[1,2]}""");

        read.Should().Throw<JsonException>();
    }
}
