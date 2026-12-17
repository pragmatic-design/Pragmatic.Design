using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Persistence.EFCore.Tests.Integration.CustomFields;

/// <summary>
///     The measuring fixture of #1135: a custom field is a key of one JSON column, known only at runtime, and a grid filters, sorts and
///     projects on it. Written by hand on each EF Core provider before <c>[HasCustomFields]</c> generates it, to learn what translates where.
/// </summary>
/// <remarks>
///     The Sql engine's side of the same measurement is <c>JsonKeyTests</c> (Pragmatic.Persistence.Sql.Core.Tests, #1118): filter, sort,
///     project and the grid page on a runtime key, on SQLite, PostgreSQL, SQL Server and MySQL.
/// </remarks>
public abstract class ARuntimeFieldKeyIsQueriedInTheDatabase : IAsyncLifetime
{
    /// <summary>A key with both quote characters: it has to travel as data, not as statement text.</summary>
    private const string OddKey = "it's \"odd\"";

    private FieldedContext _db = null!;

    protected abstract FieldedContext CreateContext();

    /// <summary>Where the provider puts a row without the field in an ascending sort: the generator has to say which, or make them agree.</summary>
    protected abstract bool NullsSortFirst { get; }

    /// <summary>Whether a key written with JSON escapes (<c>'</c> for an apostrophe) is found by the provider's read.</summary>
    protected abstract bool FindsAnEscapedKey { get; }

    // Keys written as they are: System.Text.Json's default encoder escapes a quote in a key, and SQL Server's JSON path does not match
    // the escaped form (AnEscapedKey_IsFoundWhereTheProviderDecodesIt).
    private static readonly JsonSerializerOptions Unescaped = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string Json(Dictionary<string, object> fields) => JsonSerializer.Serialize(fields, Unescaped);

    public async Task InitializeAsync()
    {
        _db = CreateContext();
        await _db.Database.EnsureCreatedAsync().ConfigureAwait(false);
        _db.Items.AddRange(
            new FieldedItem { Name = "a", Fields = Json(new() { ["color"] = "red", ["weight"] = 10 }) },
            new FieldedItem { Name = "b", Fields = Json(new() { ["color"] = "blue", ["weight"] = 9 }) },
            new FieldedItem { Name = "c", Fields = Json(new() { ["color"] = "red", ["weight"] = 100 }) },
            new FieldedItem { Name = "d", Fields = Json(new() { ["size"] = "L", [OddKey] = "found" }) },
            new FieldedItem { Name = "e", Fields = null });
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
        var locator = _db.Locate("color");

        var names = await _db.Items.Where(x => CustomFieldSql.Text(x.Fields, locator) == "red").OrderBy(x => x.Name).Select(x => x.Name).ToListAsync();

        names.Should().Equal("a", "c");
    }

    [Fact]
    public async Task AFilterOnANumberField_ComparesNumbers()
    {
        var locator = _db.Locate("weight");

        var names = await _db.Items.Where(x => CustomFieldSql.Number(x.Fields, locator) > 9.5).OrderBy(x => x.Name).Select(x => x.Name).ToListAsync();

        names.Should().Equal("a", "c");
    }

    [Fact]
    public async Task ASortOnANumberField_IsNumeric_AndKeepsTheRowsWithoutIt()
    {
        var locator = _db.Locate("weight");

        var names = await _db.Items.OrderBy(x => CustomFieldSql.Number(x.Fields, locator)).ThenBy(x => x.Name).Select(x => x.Name).ToListAsync();

        // 9 before 10 before 100: compared as text, "10" < "100" < "9".
        string[] withField = ["b", "a", "c"];
        string[] withoutField = ["d", "e"];
        names.Should().Equal(NullsSortFirst ? [.. withoutField, .. withField] : [.. withField, .. withoutField]);
    }

    [Fact]
    public async Task AProjection_ReadsTheValue_AndNullWhereTheRowHasNone()
    {
        var locator = _db.Locate("color");

        var colors = await _db.Items.OrderBy(x => x.Name).Select(x => CustomFieldSql.Text(x.Fields, locator)).ToListAsync();

        colors.Should().Equal("red", "blue", "red", null, null);
    }

    /// <summary>"Has the field": the read is null where the row has no such key, whatever else the row holds.</summary>
    [Fact]
    public async Task AFilterOnPresence_KeepsTheRowsHoldingTheField()
    {
        var locator = _db.Locate("color");

        var names = await _db.Items.Where(x => CustomFieldSql.Text(x.Fields, locator) != null).OrderBy(x => x.Name).Select(x => x.Name).ToListAsync();

        names.Should().Equal("a", "b", "c");
    }

    /// <summary>The same, after the read is projected: the predicate applies to the projected value.</summary>
    [Fact]
    public async Task AFilterOnTheProjectedValue_DropsTheNulls()
    {
        var locator = _db.Locate("color");

        var colors = await _db.Items.OrderBy(x => x.Name).Select(x => CustomFieldSql.Text(x.Fields, locator)).Where(v => v != null).ToListAsync();

        colors.Should().Equal("red", "blue", "red");
    }

    /// <summary>The key travels as data: a quote in it is part of the name, not of the statement.</summary>
    [Fact]
    public async Task AKeyWithQuotes_IsAName_NotSql()
    {
        var locator = _db.Locate(OddKey);

        var names = await _db.Items.Where(x => CustomFieldSql.Text(x.Fields, locator) == "found").Select(x => x.Name).ToListAsync();

        names.Should().Equal("d");
    }

    /// <summary>
    ///     The same key, written by the default encoder as <c>"it's"</c>: PostgreSQL and SQLite decode the key before matching it, SQL
    ///     Server's <c>JSON_VALUE</c> path does not. Whoever writes the column decides whether a quote in a field id can be read back.
    /// </summary>
    [Fact]
    public async Task AnEscapedKey_IsFoundWhereTheProviderDecodesIt()
    {
        const string key = "it's";
        _db.Items.Add(new FieldedItem { Name = "f", Fields = JsonSerializer.Serialize(new Dictionary<string, string> { [key] = "escaped" }) });
        await _db.SaveChangesAsync();
        var locator = _db.Locate(key);

        var names = await _db.Items.Where(x => CustomFieldSql.Text(x.Fields, locator) == "escaped").Select(x => x.Name).ToListAsync();

        names.Should().Equal(FindsAnEscapedKey ? ["f"] : []);
    }
}
