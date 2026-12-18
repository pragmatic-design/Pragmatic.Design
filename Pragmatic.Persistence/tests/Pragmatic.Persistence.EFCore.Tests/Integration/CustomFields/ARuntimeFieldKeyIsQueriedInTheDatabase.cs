using Microsoft.EntityFrameworkCore;
using Pragmatic.Persistence.CustomFields;
using Pragmatic.Persistence.Expressions;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Persistence.EFCore.Tests.Integration.CustomFields;

/// <summary>
///     A custom field is a key of one JSON column, known only at runtime, and a grid filters, sorts and projects on it (#1135): the reads of
///     <see cref="JsonKeyReads" />, as <see cref="EFCore.CustomFields.CustomFieldDbFunctions" /> translates them on each EF Core provider.
/// </summary>
/// <remarks>
///     First written by hand, per provider, to learn what translates where before <c>[HasCustomFields]</c> was built; now over the column and
///     the translations the framework ships. The Sql engine's side of the same measurement is <c>JsonKeyTests</c>
///     (Pragmatic.Persistence.Sql.Core.Tests, #1118).
/// </remarks>
public abstract class ARuntimeFieldKeyIsQueriedInTheDatabase : IAsyncLifetime
{
    /// <summary>A key with both quote characters: it has to travel as data, not as statement text.</summary>
    private const string OddKey = "it's \"odd\"";

    private FieldedContext _db = null!;

    protected abstract FieldedContext CreateContext();

    /// <summary>Where the provider puts a row without the field in an ascending sort: the generator has to say which, or make them agree.</summary>
    protected abstract bool NullsSortFirst { get; }

    private static CustomFieldValues Values(Action<CustomFieldValues> set)
    {
        var values = new CustomFieldValues();
        set(values);
        return values;
    }

    public async Task InitializeAsync()
    {
        _db = CreateContext();
        await _db.Database.EnsureCreatedAsync().ConfigureAwait(false);
        _db.Items.AddRange(
            new FieldedItem { Name = "a", Fields = Values(v => { v.SetText("color", "red"); v.SetNumber("weight", 10); v.SetBoolean("fragile", true); }) },
            new FieldedItem { Name = "b", Fields = Values(v => { v.SetText("color", "blue"); v.SetNumber("weight", 9); v.SetBoolean("fragile", false); }) },
            new FieldedItem { Name = "c", Fields = Values(v => { v.SetText("color", "red"); v.SetNumber("weight", 100); }) },
            new FieldedItem { Name = "d", Fields = Values(v => { v.SetText("size", "L"); v.SetText(OddKey, "found"); v.SetText("it's", "apostrophe"); }) },
            new FieldedItem { Name = "e" });
        await _db.SaveChangesAsync().ConfigureAwait(false);
        _db.ChangeTracker.Clear();
    }

    public async Task DisposeAsync()
    {
        await _db.Database.EnsureDeletedAsync().ConfigureAwait(false);
        await _db.DisposeAsync().ConfigureAwait(false);
    }

    [Fact]
    public async Task AFilterOnATextField_FindsTheRowsHoldingTheValue_AndNoneWithoutTheField()
    {
        var (id, path) = Key("color");

        var names = await _db.Items.Where(x => JsonKeyReads.Text(x.Fields, id, path) == "red").OrderBy(x => x.Name).Select(x => x.Name).ToListAsync();

        names.Should().Equal("a", "c");
    }

    [Fact]
    public async Task AFilterOnANumberField_ComparesNumbers()
    {
        var (id, path) = Key("weight");

        var names = await _db.Items.Where(x => JsonKeyReads.Number(x.Fields, id, path) > 9.5).OrderBy(x => x.Name).Select(x => x.Name).ToListAsync();

        names.Should().Equal("a", "c");
    }

    [Fact]
    public async Task AFilterOnABooleanField_ComparesBooleans_AndNoneWithoutTheField()
    {
        var (id, path) = Key("fragile");

        var fragile = await _db.Items.Where(x => JsonKeyReads.Boolean(x.Fields, id, path) == true).Select(x => x.Name).ToListAsync();
        var sturdy = await _db.Items.Where(x => JsonKeyReads.Boolean(x.Fields, id, path) == false).Select(x => x.Name).ToListAsync();

        fragile.Should().Equal("a");
        sturdy.Should().Equal("b");
    }

    [Fact]
    public async Task ASortOnANumberField_IsNumeric_AndKeepsTheRowsWithoutIt()
    {
        var (id, path) = Key("weight");

        var names = await _db.Items.OrderBy(x => JsonKeyReads.Number(x.Fields, id, path)).ThenBy(x => x.Name).Select(x => x.Name).ToListAsync();

        // 9 before 10 before 100: compared as text, "10" < "100" < "9".
        string[] withField = ["b", "a", "c"];
        string[] withoutField = ["d", "e"];
        names.Should().Equal(NullsSortFirst ? [.. withoutField, .. withField] : [.. withField, .. withoutField]);
    }

    [Fact]
    public async Task AProjection_ReadsTheValue_AndNullWhereTheRowHasNone()
    {
        var (id, path) = Key("color");

        var colors = await _db.Items.OrderBy(x => x.Name).Select(x => JsonKeyReads.Text(x.Fields, id, path)).ToListAsync();

        colors.Should().Equal("red", "blue", "red", null, null);
    }

    /// <summary>"Has the field": the read is null where the row has no such key, whatever else the row holds.</summary>
    [Fact]
    public async Task AFilterOnPresence_KeepsTheRowsHoldingTheField()
    {
        var (id, path) = Key("color");

        var names = await _db.Items.Where(x => JsonKeyReads.Text(x.Fields, id, path) != null).OrderBy(x => x.Name).Select(x => x.Name).ToListAsync();

        names.Should().Equal("a", "b", "c");
    }

    /// <summary>The same, after the read is projected: the predicate applies to the projected value.</summary>
    [Fact]
    public async Task AFilterOnTheProjectedValue_DropsTheNulls()
    {
        var (id, path) = Key("color");

        var colors = await _db.Items.OrderBy(x => x.Name).Select(x => JsonKeyReads.Text(x.Fields, id, path)).Where(v => v != null).ToListAsync();

        colors.Should().Equal("red", "blue", "red");
    }

    /// <summary>The key travels as data: a quote in it is part of the name, not of the statement.</summary>
    [Fact]
    public async Task AKeyWithQuotes_IsAName_NotSql()
    {
        var (id, path) = Key(OddKey);

        var names = await _db.Items.Where(x => JsonKeyReads.Text(x.Fields, id, path) == "found").Select(x => x.Name).ToListAsync();

        names.Should().Equal("d");
    }

    /// <summary>
    ///     An apostrophe in a key is found on every provider: the converter writes keys unescaped. Written by the default encoder as
    ///     <c>"it's"</c>, SQL Server's <c>JSON_VALUE</c> path did not match it (measured when the column was written by hand).
    /// </summary>
    [Fact]
    public async Task AKeyWithAnApostrophe_IsFound_AsTheConverterWritesIt()
    {
        var (id, path) = Key("it's");

        var names = await _db.Items.Where(x => JsonKeyReads.Text(x.Fields, id, path) == "apostrophe").Select(x => x.Name).ToListAsync();

        names.Should().Equal("d");
    }

    private static (string Id, string Path) Key(string fieldId) => (fieldId, JsonKeyReads.PathOf(fieldId));
}
