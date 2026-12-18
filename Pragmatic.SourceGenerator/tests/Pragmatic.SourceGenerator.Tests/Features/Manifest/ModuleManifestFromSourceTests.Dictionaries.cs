using System.Linq;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Manifest;

public partial class ModuleManifestFromSourceTests
{
    /// <summary>
    ///     A type of its own that is a dictionary (custom field values, #1135) is published as its dictionary interface, the JSON object it
    ///     is written as, and never as a DTO of its <c>Keys</c>, <c>Values</c> and <c>Count</c>.
    /// </summary>
    /// <remarks>
    ///     Described as a DTO, a generated client deserialised <c>{"floor": 3}</c> into a type with no such member, and could only expose
    ///     its <c>JsonElement</c> values as <c>object</c> (PRAG2301, which failed the Showcase's Blazor client).
    /// </remarks>
    [Fact]
    public void ADictionaryTypeOfItsOwn_IsPublishedAsADictionary()
    {
        const string declaration = """
            public sealed class Extras : IReadOnlyDictionary<string, int>
            {
                private readonly Dictionary<string, int> _values = new();
                public int this[string key] => _values[key];
                public IEnumerable<string> Keys => _values.Keys;
                public IEnumerable<int> Values => _values.Values;
                public int Count => _values.Count;
                public bool ContainsKey(string key) => _values.ContainsKey(key);
                public bool TryGetValue(string key, out int value) => _values.TryGetValue(key, out value);
                public IEnumerator<KeyValuePair<string, int>> GetEnumerator() => _values.GetEnumerator();
                System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
            }

            [MapFrom<Thing>]
            public partial class ThingDto
            {
                public string Name { get; init; } = "";
                [MapIgnore] public Extras Extras { get; set; } = new();
            }

            [Query<Thing, ThingDto>]
            [Endpoint(HttpVerb.Get, "api/things")]
            public partial class ListThingsQuery { }
            """;

        Named(TypeProperties(declaration, "ThingDto"), "Extras").GetProperty("type").GetString()
            .Should().Be("System.Collections.Generic.IReadOnlyDictionary<string, int>");
        Manifest(declaration).GetProperty("types").EnumerateArray()
            .Select(t => t.GetProperty("type").GetString())
            .Should().NotContain(t => t != null && t.EndsWith("Extras"), "its Keys, Values and Count are not what the wire carries");
    }
}
