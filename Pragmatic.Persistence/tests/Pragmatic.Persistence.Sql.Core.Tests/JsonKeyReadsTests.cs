using System.Text.Json;
using Pragmatic.Persistence.Expressions;
using Pragmatic.Persistence.Sql.Core.Tests.JsonKeys;
using Xunit;

namespace Pragmatic.Persistence.Sql.Core.Tests;

/// <summary>
///     The reads of <see cref="JsonKeyReads" />, the calls a grid on a custom field builds (#1135), translated by this engine as its other runtime keys:
///     the key a parameter, the value cast to the read's type, NULL where the row has no such key. The path argument is the EF Core providers'
///     locator; this engine walks by the key.
/// </summary>
[Collection("databases")]
public class JsonKeyReadsTests(TestDatabases databases)
{
    public static TheoryData<SqlDialect> Dialects => [SqlDialect.Sqlite, SqlDialect.PostgreSql, SqlDialect.SqlServer, SqlDialect.MySql, SqlDialect.Oracle];

    [Fact]
    public void A_read_renders_the_key_as_a_parameter()
    {
        var (key, path) = ("Title", JsonKeyReads.PathOf("Title"));
        IQueryable<FieldedDocument> postgres = new SqlSession(new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"), SqlDialect.PostgreSql).Query<FieldedDocument>();

        Assert.EndsWith(" WHERE ((t.\"Spec\" ->> @p0) = @p1)", postgres.Where(d => JsonKeyReads.Text(d.Spec, key, path) == "x").ToSql(), StringComparison.Ordinal);
        Assert.Contains("CAST(t.\"Spec\" ->> @p0 AS", postgres.Where(d => JsonKeyReads.Number(d.Spec, key, path) > 3).ToSql(), StringComparison.Ordinal);
        Assert.DoesNotContain("Title", postgres.Where(d => JsonKeyReads.Boolean(d.Spec, key, path) == true).ToSql(), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public async Task A_read_filters_and_sorts_by_its_type_and_reads_null_without_the_key(SqlDialect dialect)
    {
        if (dialect != SqlDialect.Sqlite && databases.DockerUnavailable is not null)
            return;
        using var session = databases.Session(dialect);
        using var transaction = session.BeginTransaction();
        var batch = Guid.NewGuid().ToString("N")[..8];
        foreach (var (suffix, json) in new[]
                 {
                     ("a", """{"color":"red","weight":42,"fragile":true}"""),
                     ("b", """{"color":"blue","weight":7,"fragile":false}"""),
                     ("c", """{"weight":100}"""),
                     ("d", """{}"""),
                 })
            await session.InsertAsync(new FieldedDocument { Id = Guid.NewGuid(), Name = batch + "-" + suffix, Spec = JsonSerializer.Deserialize(json, FieldsJsonContext.Default.DictionaryStringJsonElement)! });

        var prefix = batch + "-%";
        var (color, weight, fragile) = (Key("color"), Key("weight"), Key("fragile"));
        IQueryable<FieldedDocument> rows = session.Query<FieldedDocument>();

        Assert.Equal([batch + "-a"], await rows.Where(d => Sql.Like(d.Name, prefix) && JsonKeyReads.Text(d.Spec, color.Id, color.Path) == "red").Select(d => d.Name).ToListAsync());
        Assert.Equal([batch + "-a", batch + "-c"], await rows.Where(d => Sql.Like(d.Name, prefix) && JsonKeyReads.Number(d.Spec, weight.Id, weight.Path) > 10).OrderBy(d => d.Name).Select(d => d.Name).ToListAsync());
        Assert.Equal([batch + "-a"], await rows.Where(d => Sql.Like(d.Name, prefix) && JsonKeyReads.Boolean(d.Spec, fragile.Id, fragile.Path) == true).Select(d => d.Name).ToListAsync());
        Assert.Equal([batch + "-b"], await rows.Where(d => Sql.Like(d.Name, prefix) && JsonKeyReads.Boolean(d.Spec, fragile.Id, fragile.Path) == false).Select(d => d.Name).ToListAsync());
        Assert.Equal(2, await rows.Where(d => Sql.Like(d.Name, prefix) && JsonKeyReads.Text(d.Spec, color.Id, color.Path) == null).CountAsync()); // c and d

        // 7 before 42 before 100: compared as text, "100" < "42" < "7". The rows without the key are kept, wherever the database puts NULL.
        var sorted = await rows.Where(d => Sql.Like(d.Name, prefix)).OrderBy(d => JsonKeyReads.Number(d.Spec, weight.Id, weight.Path)).Select(d => d.Name).ToListAsync();
        Assert.Equal(4, sorted.Count);
        Assert.Equal([batch + "-b", batch + "-a", batch + "-c"], sorted.Where(n => n != batch + "-d"));
    }

    private static (string Id, string Path) Key(string id) => (id, JsonKeyReads.PathOf(id));
}
