using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Serialization;

/// <summary>
///     A generated response writer writes an option-set value as its key, as the option set's converter does, and names that
///     converter as the one the enum may be claimed by: with the name, the host's check would find a converter it does not
///     expect and hand every response with the enum back to the serializer.
/// </summary>
/// <remarks>
///     The writer is planned alone here, without the generator that writes <c>{Enum}Options</c>; the source declares that class
///     as the generator does (<c>AnOptionSetTravelsAsItsKeyTests</c> runs the real one), so the shape the writer names compiles.
/// </remarks>
public class AResponseWriterWritesAnOptionSetAsItsKeyTests
{
    private const string Source = """
        using Pragmatic.Persistence.OptionSets;

        namespace Shop;

        [OptionSet]
        public enum OrderStatus { Draft, [Option("sent")] Submitted }

        public sealed class OrderStatusOptions
        {
            public sealed class Json : System.Text.Json.Serialization.JsonConverter<OrderStatus>
            {
                public override OrderStatus Read(ref System.Text.Json.Utf8JsonReader reader, System.Type typeToConvert, System.Text.Json.JsonSerializerOptions options) => default;
                public override void Write(System.Text.Json.Utf8JsonWriter writer, OrderStatus value, System.Text.Json.JsonSerializerOptions options) { }
            }
        }

        public sealed class OrderDto
        {
            public OrderStatus Status { get; set; }
        }

        public static class Samples
        {
            public static OrderDto Sent() => new() { Status = OrderStatus.Submitted };
        }
        """;

    [Fact]
    public void TheWriterWritesTheKey()
    {
        var writer = CompiledResponseWriter.For(Source, CompiledResponseWriter.Named("Shop.OrderDto"));

        writer.Rejection.Should().BeNull();
        writer.Write(writer.Sample("Sent")).Should().Be("{\"status\":\"sent\"}");
    }

    [Fact]
    public void TheShapeNamesTheOptionSetConverter()
    {
        var writer = CompiledResponseWriter.For(Source, CompiledResponseWriter.Named("Shop.OrderDto"));

        writer.Generated.Should().Contain("typeof(global::Shop.OrderStatusOptions.Json)");
    }
}
