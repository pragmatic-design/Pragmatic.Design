using System.Text.Json;
using Pragmatic.Internationalization.Types;
using Pragmatic.Persistence.CustomFields;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Persistence.Tests.CustomFields;

/// <summary><see cref="CustomFieldValues" />, <see cref="CustomFieldIds" /> and <see cref="CustomFieldReads" />.</summary>
public sealed class CustomFieldValuesTests
{
    [Fact]
    public void TheColumn_RoundTrips_AndDropsNulls()
    {
        var values = CustomFieldValues.Parse("""{"b":2,"a":"x","gone":null,"t":{"en":"Blue"}}""");

        values.ToJson().Should().Be("""{"a":"x","b":2,"t":{"en":"Blue"}}""");
        CustomFieldValues.Parse(values.ToJson()).Should().Be(values);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{}")]
    public void NoColumn_IsNoValues(string? json) => CustomFieldValues.Parse(json).Count.Should().Be(0);

    [Fact]
    public void SettingNull_RemovesTheValue()
    {
        var values = new CustomFieldValues();
        values.SetText("a", "x");
        values.SetNumber("n", 1.5m);
        values.SetBoolean("b", true);
        values.SetDate("d", new DateOnly(2026, 12, 17));

        values.ToJson().Should().Be("""{"a":"x","b":true,"d":"2026-12-17","n":1.5}""");

        values.SetText("a", null);
        values.ContainsKey("a").Should().BeFalse();
    }

    [Fact]
    public void Equality_IsByValue()
    {
        CustomFieldValues.Parse("""{"n":1.0}""").Should().Be(CustomFieldValues.Parse("""{"n":1.0}"""));
        CustomFieldValues.Parse("""{"n":1}""").Should().NotBe(CustomFieldValues.Parse("""{"n":2}"""));
    }

    [Fact]
    public void AClone_DoesNotFollowTheOriginal()
    {
        var values = CustomFieldValues.Parse("""{"a":"x"}""");
        var copy = values.Clone();

        values.SetText("a", "y");

        copy.ToJson().Should().Be("""{"a":"x"}""");
    }

    /// <summary>A write sends the fields it changes: a value sets, a null removes, a field left out keeps its value, and the row is not touched.</summary>
    [Fact]
    public void AWrite_MergesTheFieldsItSends()
    {
        var row = CustomFieldValues.Parse("""{"cost":10,"floor":2,"wing":"east"}""");

        var written = row.With(CustomFieldValues.Parse("""{"floor":3}""").Concat([new("wing", JsonDocument.Parse("null").RootElement)]));

        written.ToJson().Should().Be("""{"cost":10,"floor":3}""");
        row.ToJson().Should().Be("""{"cost":10,"floor":2,"wing":"east"}""");
    }

    [Theory]
    [InlineData("color", true)]
    [InlineData("vat_code-2", true)]
    [InlineData("2nd", false)]
    [InlineData("it's", false)]
    [InlineData("a b", false)]
    [InlineData("", false)]
    [InlineData("è", false)]
    public void AFieldId_UsesTheRestrictedAlphabet(string id, bool valid) => CustomFieldIds.IsValid(id).Should().Be(valid);

    [Fact]
    public void AFieldId_IsAtMost64Characters()
    {
        CustomFieldIds.IsValid(new string('a', 64)).Should().BeTrue();
        CustomFieldIds.IsValid(new string('a', 65)).Should().BeFalse();
    }

    private static CustomFieldDefinition Field(string id, CustomFieldKind kind, string? read = null)
        => new(id, kind, new LocalizedString(), false, [], null, 0, read, null);

    /// <summary>A field the caller may not read is absent, not null; a value without a definition is dropped.</summary>
    [Fact]
    public void AReader_GetsOnlyTheFieldsItMayRead()
    {
        var values = CustomFieldValues.Parse("""{"open":"a","salary":100,"orphan":"z"}""");
        CustomFieldDefinition[] definitions =
        [
            Field("open", CustomFieldKind.Text),
            Field("salary", CustomFieldKind.Number, read: "hr.salary.read"),
        ];

        values.ReadableBy(definitions, new Fakes.FakeCurrentUser(true)).Keys.Should().Equal("open");
        values.ReadableBy(definitions, new Fakes.FakeCurrentUser(true, ["hr.salary.read"])).Keys.Should().Equal("open", "salary");
    }
}
