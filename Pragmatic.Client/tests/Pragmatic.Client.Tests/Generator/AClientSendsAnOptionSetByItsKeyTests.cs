using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Client.Tests.Generator;

/// <summary>
///     A generated client puts an option-set enum on the wire as the server does: by the key the manifest's
///     <c>"keys"</c> lists, in a body and in a query string. Sent by name, the server would refuse it.
/// </summary>
/// <remarks>
///     Run on the compiled client, not read from its source: the generated context, the enum and the query helper decide
///     the bytes together, and only running them shows what goes out. <c>Shelf</c>, a plain enum, is the control.
/// </remarks>
public class AClientSendsAnOptionSetByItsKeyTests : PragmaticClientGeneratorTestBase
{
    private const string Manifest = """
        {
            "$schema": "pragmatic-manifest/v1",
            "version": "1.0.0",
            "assembly": "Shop.Orders",
            "boundaries": [],
            "endpoints": [
                {
                    "operationId": "Orders.ListOrders",
                    "httpMethod": "Get",
                    "fullRoute": "/api/orders",
                    "successStatusCode": 200,
                    "isVoid": false,
                    "response": { "type": "global::Shop.OrderDto" },
                    "parameters": [
                        { "name": "status", "in": "query", "type": "global::Shop.OrderStatus?", "isRequired": false }
                    ]
                }
            ],
            "types": [
                {
                    "type": "global::Shop.OrderDto",
                    "simpleName": "OrderDto",
                    "kind": "dto",
                    "properties": [
                        { "name": "Status", "type": "OrderStatus", "isRequired": false, "isNullable": false, "isEnum": true },
                        { "name": "Shelf", "type": "Shelf", "isRequired": false, "isNullable": false, "isEnum": true }
                    ]
                },
                {
                    "type": "global::Shop.OrderStatus",
                    "simpleName": "OrderStatus",
                    "kind": "enum",
                    "values": ["Draft", "Submitted"],
                    "keys": ["draft", "sent"]
                },
                {
                    "type": "global::Shop.Shelf",
                    "simpleName": "Shelf",
                    "kind": "enum",
                    "values": ["Cold", "Ambient"]
                }
            ],
            "actions": [],
            "permissions": []
        }
        """;

    [Fact]
    public void ABody_ReadsAndWritesTheKey()
    {
        var client = CompileClient(Manifest);
        var dto = client.GetType("Showcase.BlazorClient.OrderDto", throwOnError: true)!;

        var read = JsonSerializer.Deserialize("""{"status":"sent","shelf":"Ambient"}""", Info(client, dto))!;

        dto.GetProperty("Status")!.GetValue(read)!.ToString().Should().Be("Submitted");
        dto.GetProperty("Shelf")!.GetValue(read)!.ToString().Should().Be("Ambient", "a plain enum still travels by name");
        JsonSerializer.Serialize(read, Info(client, dto)).Should().Be("""{"status":"sent","shelf":"Ambient"}""");
    }

    [Fact]
    public async Task AQueryValue_IsTheKey()
    {
        var client = CompileClient(Manifest);
        var handler = new RecordingHandler();
        var instance = Activator.CreateInstance(
            client.GetType("Showcase.BlazorClient.OrdersHttpClient", throwOnError: true)!,
            new HttpClient(handler) { BaseAddress = new Uri("http://host") })!;
        var status = Enum.Parse(client.GetType("Showcase.BlazorClient.OrderStatus", throwOnError: true)!, "Submitted");

        var call = (Task)instance.GetType().GetMethod("ListOrders")!.Invoke(instance, [status, CancellationToken.None])!;
        await call.ConfigureAwait(true);

        handler.Requested!.Query.Should().Be("?status=sent");
    }

    private static JsonTypeInfo Info(System.Reflection.Assembly client, Type type)
    {
        // The way the generated client asks: the context's own GetTypeInfo(Type), on its own options.
        var context = (System.Text.Json.Serialization.JsonSerializerContext)client
            .GetType("Showcase.BlazorClient.Generated.PragmaticJsonContext", throwOnError: true)!
            .GetProperty("Default")!.GetValue(null)!;
        return context.GetTypeInfo(type)
               ?? throw new Xunit.Sdk.XunitException($"The generated context does not cover {type}.");
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public Uri? Requested { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requested = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"status":"draft","shelf":"Cold"}""", Encoding.UTF8, "application/json"),
            });
        }
    }
}
