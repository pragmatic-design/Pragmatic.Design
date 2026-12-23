using System.Text.Json;
using Pragmatic.Persistence.Documents.Conversion;
using Pragmatic.Persistence.Documents.Mongo.Bson;
using Pragmatic.Persistence.Documents.Planning;
using Xunit;

namespace Pragmatic.Persistence.Documents.Core.Tests;

/// <summary>
///     A row's custom field values on the documents engine (#1149), without a server: written as a subdocument of native BSON values and read
///     back as the JSON they came from, and a field's id — a value the caller sends — refused as a field name wherever it could name another.
/// </summary>
public class CustomFieldStorageTests
{
    [Fact]
    public void Values_AreWrittenAsNativeBson_AndReadBackAsTheirJson()
    {
        using var json = JsonDocument.Parse("""{"wing":"east","weight":3.5,"big":1e300,"pool":true,"opened":"2026-12-17","label":{"en":"East","it":"Est"},"tags":["a",1]}""");
        var values = json.RootElement.EnumerateObject().Select(p => new KeyValuePair<string, JsonElement>(p.Name, p.Value)).ToList();

        var writer = new BsonWriter();
        writer.StartDocument();
        DocJsonTrees.WriteObject(writer, "CustomFields", values);
        writer.EndDocument();

        Assert.True(new BsonDocument(writer.Written).TryGetDocument("CustomFields", out var stored));
        // Native types, so a query compares a number with numbers and a text with texts.
        Assert.Equal(BsonType.String, stored.TypeOf("wing"));
        Assert.Equal(BsonType.Decimal128, stored.TypeOf("weight"));
        Assert.Equal(BsonType.Double, stored.TypeOf("big")); // past what a Decimal128 holds
        Assert.Equal(BsonType.Boolean, stored.TypeOf("pool"));
        Assert.Equal(BsonType.String, stored.TypeOf("opened")); // a date stays its yyyy-MM-dd text, ordered as one
        Assert.Equal(BsonType.Document, stored.TypeOf("label"));
        Assert.Equal(BsonType.Array, stored.TypeOf("tags"));

        using var read = JsonDocument.Parse(DocJsonTrees.ReadObject(stored.Bytes.Span));
        var back = read.RootElement;
        Assert.Equal("east", back.GetProperty("wing").GetString());
        Assert.Equal(3.5m, back.GetProperty("weight").GetDecimal());
        Assert.Equal(1e300, back.GetProperty("big").GetDouble());
        Assert.True(back.GetProperty("pool").GetBoolean());
        Assert.Equal("2026-12-17", back.GetProperty("opened").GetString());
        Assert.Equal("Est", back.GetProperty("label").GetProperty("it").GetString());
        Assert.Equal(["a", "1"], back.GetProperty("tags").EnumerateArray().Select(e => e.ToString()));
    }

    [Fact]
    public void NoValues_AreANull_NotAnEmptyDocument()
    {
        var writer = new BsonWriter();
        writer.StartDocument();
        DocJsonTrees.WriteObject(writer, "CustomFields", null);
        writer.EndDocument();

        Assert.Equal(BsonType.Null, new BsonDocument(writer.Written).TypeOf("CustomFields"));
    }

    [Theory]
    [InlineData("weight")]
    [InlineData("floor_area-m2")]
    [InlineData("città")]
    public void AFieldId_NamesTheFieldUnderTheValues(string id)
    {
        Assert.Equal("CustomFields." + id, DocFieldNames.Child("CustomFields", id));
        var key = DocOrderKey.Under("CustomFields").Child(id);
        Assert.Equal("CustomFields." + id, key.Mongo);
        Assert.Equal($"c[\"CustomFields\"][\"{id}\"]", key.Cosmos);
    }

    [Theory]
    [InlineData("")]
    [InlineData("$where")] // an operator in a field name's place
    [InlineData("a.b")] // another field than the one named: CustomFields.a.b
    [InlineData("x\"]) OR 1=1 --")] // out of Cosmos DB's bracket path
    [InlineData("x\\")]
    [InlineData("x\0y")]
    public void AHostileFieldId_IsRefused_InTheFilterAndInTheSort(string id)
    {
        Assert.Throws<ArgumentException>(() => DocFieldNames.Child("CustomFields", id));
        Assert.Throws<ArgumentException>(() => DocFieldNames.Key(id));
        Assert.Throws<ArgumentException>(() => DocOrderKey.Under("CustomFields").Child(id));
    }
}
