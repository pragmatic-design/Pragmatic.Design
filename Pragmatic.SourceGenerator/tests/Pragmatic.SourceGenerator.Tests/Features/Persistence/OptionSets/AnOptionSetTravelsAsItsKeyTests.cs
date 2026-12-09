using System.Text.Json;
using System.Text.Json.Serialization;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence.OptionSets;

/// <summary>
///     On the wire an option-set value is its key, as in the column: the generated converter writes it and reads it back, and
///     refuses what is not a key: the field's name, a number, a key in another case. It is the converter the assembly's
///     registration adds, in place of <c>[FastEnum]</c>'s when the enum has both.
/// </summary>
public class AnOptionSetTravelsAsItsKeyTests
{
    private static readonly Type Status = OptionSetCompilation.Type("Shop.Orders.Enums.OrderStatus");

    private static readonly JsonSerializerOptions Json = new()
    {
        Converters = { (JsonConverter)Activator.CreateInstance(OptionSetCompilation.Type("Shop.Orders.Enums.OrderStatusOptions+Json"))! },
    };

    [Fact]
    public void AValueIsWrittenAsItsKey()
    {
        JsonSerializer.Serialize(Enum.Parse(Status, "Submitted"), Status, Json).Should().Be("\"sent\"");
    }

    [Fact]
    public void AKeyIsReadBackAsItsValue()
    {
        JsonSerializer.Deserialize("\"sent\"", Status, Json).Should().Be(Enum.Parse(Status, "Submitted"));
    }

    [Theory]
    [InlineData("\"Submitted\"")]
    [InlineData("\"SENT\"")]
    [InlineData("1")]
    [InlineData("\"1\"")]
    [InlineData("null")]
    public void WhatIsNotAKey_IsRefused(string json)
    {
        var read = () => JsonSerializer.Deserialize(json, Status, Json);

        read.Should().Throw<JsonException>();
    }

    [Fact]
    public void TheRegistrationAddsTheOptionSetConverter()
    {
        var registration = OptionSetCompilation.Assembly.GetTypes().Single(t => t.Name == "PragmaticFastEnumJsonConverters");
        var options = new JsonSerializerOptions();

        registration.GetMethod("AddTo")!.Invoke(null, [options]);

        options.Converters.Select(c => c.GetType().FullName).Should().Contain("Shop.Orders.Enums.OrderStatusOptions+Json");
    }

    /// <summary>With [FastEnum] too, the enum still has one converter, the key's: two for one type, and the first registered would win.</summary>
    [Fact]
    public void AFastEnumOptionSet_IsConvertedOnlyByItsKey()
    {
        var assembly = OptionSetCompilation.Compile("""
            namespace Pragmatic { [System.AttributeUsage(System.AttributeTargets.Enum)] public sealed class FastEnumAttribute : System.Attribute { } }
            namespace Shop.Billing.Enums
            {
                [Pragmatic.FastEnum, Pragmatic.Persistence.OptionSets.OptionSet]
                public enum InvoiceState { Open, Paid }
            }
            """);
        var options = new JsonSerializerOptions();

        assembly.GetTypes().Single(t => t.Name == "PragmaticFastEnumJsonConverters").GetMethod("AddTo")!.Invoke(null, [options]);

        options.Converters.Select(c => c.GetType().FullName).Should().Equal("Shop.Billing.Enums.InvoiceStateOptions+Json");
        assembly.GetType("Shop.Billing.Enums.InvoiceStateJsonConverter").Should().BeNull("[FastEnum]'s converter would write the name");
    }
}
