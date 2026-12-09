using Pragmatic.Client.Cli;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Client.Tests.Cli;

/// <summary>
///     The TypeScript client types an option-set enum as the union of its keys, which are what the API sends and accepts;
///     a plain enum, the control, stays the union of its names.
/// </summary>
public class ATsClientTypesAnOptionSetByItsKeysTests
{
    private const string Manifest = """
        {
            "assembly": "Shop.Orders",
            "endpoints": [],
            "types": [
                { "type": "global::Shop.OrderStatus", "simpleName": "OrderStatus", "kind": "enum",
                  "values": ["Draft", "Submitted"], "keys": ["draft", "it's-sent"] },
                { "type": "global::Shop.Shelf", "simpleName": "Shelf", "kind": "enum", "values": ["Cold", "Ambient"] }
            ]
        }
        """;

    [Fact]
    public void AnOptionSet_IsTheUnionOfItsKeys()
    {
        var types = TsEmitter.Emit(ManifestJson.Read(Manifest)[0], Manifest)["types.ts"];

        // A key is the author's text, so a quote in it is escaped rather than closing the literal.
        types.Should().Contain("export type OrderStatus = 'draft' | 'it\\'s-sent';");
        types.Should().Contain("export type Shelf = 'Cold' | 'Ambient';");
    }
}
