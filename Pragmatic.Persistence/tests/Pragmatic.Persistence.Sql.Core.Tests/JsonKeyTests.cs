using System.Text.Json;
using Pragmatic.Persistence.Sql.Core.Tests.JsonKeys;
using Pragmatic.Persistence.Sql.Core.Tests.RawJson;
using Xunit;

namespace Pragmatic.Persistence.Sql.Core.Tests;

/// <summary>
///     A key known only at runtime (a custom field's id) read from a JSON column: <c>RootElement.GetProperty(key)</c> ending in a typed getter, and
///     a JSON-mapped dictionary's indexer and <c>ContainsKey</c>. The key is a parameter, matched by equality, never written into the statement;
///     a missing key is NULL. On Oracle, whose JSON paths are literals, the key is a path variable passed as a value.
/// </summary>
[Collection("databases")]
public class JsonKeyTests(TestDatabases databases)
{
    public static TheoryData<SqlDialect> Dialects => [SqlDialect.Sqlite, SqlDialect.PostgreSql, SqlDialect.SqlServer, SqlDialect.MySql, SqlDialect.Oracle];

    private static SqlSession Session(SqlDialect dialect) => new(new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"), dialect);

    [Fact]
    public void A_key_renders_per_dialect_as_a_parameter()
    {
        var key = "Title";
        IQueryable<RawDocument> postgres = Session(SqlDialect.PostgreSql).Query<RawDocument>();
        Assert.EndsWith(" WHERE ((t.\"Spec\" ->> @p0) = @p1)", postgres.Where(r => r.Spec.RootElement.GetProperty(key).GetString() == "x").ToSql(), StringComparison.Ordinal);
        Assert.EndsWith(" WHERE (CAST(t.\"Spec\" ->> @p0 AS integer) > @p1)", postgres.Where(r => r.Spec.RootElement.GetProperty(key).GetInt32() > 3).ToSql(), StringComparison.Ordinal);
        Assert.EndsWith(" WHERE (CAST(t.\"Spec\" ->> @p0 AS numeric) > @p1)", postgres.Where(r => r.Spec.RootElement.GetProperty(key).GetDecimal() > 3m).ToSql(), StringComparison.Ordinal);
        Assert.EndsWith(" WHERE (((t.\"Spec\" -> 'Author') ->> @p0) = @p1)",postgres.Where(r => r.Spec.RootElement.GetProperty("Author").GetProperty(key).GetString() == "x").ToSql(), StringComparison.Ordinal);
        Assert.EndsWith(" ORDER BY (t.\"Spec\" ->> @p0)", postgres.OrderBy(r => r.Spec.RootElement.GetProperty(key).GetString()).ToSql(), StringComparison.Ordinal);

        IQueryable<RawDocument> sqlite = Session(SqlDialect.Sqlite).Query<RawDocument>();
        Assert.EndsWith(" WHERE ((SELECT jk.value FROM json_each(t.\"Spec\") jk WHERE jk.key = @p0) = @p1)", sqlite.Where(r => r.Spec.RootElement.GetProperty(key).GetString() == "x").ToSql(), StringComparison.Ordinal);

        IQueryable<RawDocument> sqlServer = Session(SqlDialect.SqlServer).Query<RawDocument>();
        Assert.EndsWith(" WHERE (CAST((SELECT jk.[value] FROM OPENJSON(t.[Spec]) jk WHERE jk.[key] = @p0) AS int) > @p1)", sqlServer.Where(r => r.Spec.RootElement.GetProperty(key).GetInt32() > 3).ToSql(), StringComparison.Ordinal);

        IQueryable<RawDocument> mySql = Session(SqlDialect.MySql).Query<RawDocument>();
        Assert.EndsWith(" WHERE (JSON_UNQUOTE(JSON_EXTRACT(t.\"Spec\", CONCAT('$.', JSON_QUOTE(@p0)))) = @p1)", mySql.Where(r => r.Spec.RootElement.GetProperty(key).GetString() == "x").ToSql(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_dictionary_column_reads_a_key_and_tests_its_presence()
    {
        var key = "Title";
        IQueryable<LabelledDocument> postgres = Session(SqlDialect.PostgreSql).Query<LabelledDocument>();
        Assert.EndsWith(" WHERE ((t.\"Spec\" ->> @p0) = @p1)", postgres.Where(d => d.Spec[key] == "x").ToSql(), StringComparison.Ordinal);
        Assert.EndsWith(" WHERE ((t.\"Spec\" -> @p0) IS NOT NULL)", postgres.Where(d => d.Spec.ContainsKey(key)).ToSql(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_compiled_chain_renders_what_the_runtime_path_renders()
    {
        var session = Session(SqlDialect.PostgreSql);
        var key = "Title";
        IQueryable<RawDocument> composed = session.Query<RawDocument>();
        Assert.Equal(
            session.Query<RawDocument>().Where((r, k) => r.Spec.RootElement.GetProperty(k).GetString() == "x", key).ToSql(),
            composed.Where(r => r.Spec.RootElement.GetProperty(key).GetString() == "x").ToSql());
        Assert.Equal(
            session.Query<RawDocument>().Where((r, k) => r.Spec.RootElement.GetProperty(k).GetDecimal() > 3m, key).ToSql(),
            composed.Where(r => r.Spec.RootElement.GetProperty(key).GetDecimal() > 3m).ToSql());
        Assert.Equal(
            session.Query<RawDocument>().OrderBy(r => r.Spec.RootElement.GetProperty("Title").GetString()).ToSql(),
            composed.OrderBy(r => r.Spec.RootElement.GetProperty("Title").GetString()).ToSql());
        IQueryable<LabelledDocument> labelled = session.Query<LabelledDocument>();
        Assert.Equal(
            session.Query<LabelledDocument>().Where((d, k) => d.Spec[k] == "x", key).ToSql(),
            labelled.Where(d => d.Spec[key] == "x").ToSql());
        Assert.Equal(
            session.Query<LabelledDocument>().Where((d, k) => d.Spec.ContainsKey(k), key).ToSql(),
            labelled.Where(d => d.Spec.ContainsKey(key)).ToSql());
    }

    [Fact]
    public void Two_runtime_selects_of_constant_keys_are_two_shapes()
    {
        // A constant key is a literal path in the statement: the plan cached by the tree's shape must not answer for another key.
        IQueryable<RawDocument> documents = Session(SqlDialect.PostgreSql).Query<RawDocument>();
        Assert.EndsWith("SELECT CAST(t.\"Spec\" ->> 'Pages' AS integer) FROM \"Documents\" t", documents.Select(r => r.Spec.RootElement.GetProperty("Pages").GetInt32()).ToSql(), StringComparison.Ordinal);
        Assert.EndsWith("SELECT CAST(t.\"Spec\" ->> 'Count' AS integer) FROM \"Documents\" t", documents.Select(r => r.Spec.RootElement.GetProperty("Count").GetInt32()).ToSql(), StringComparison.Ordinal);
    }

    [Fact]
    public void Oracle_passes_a_key_known_only_at_runtime_as_a_path_variable()
    {
        // Oracle's JSON path is a literal (ORA-40454 for a bound path), but a path variable is not: '$[$k]' reads the member whose key is the value passed.
        var key = "Title";
        IQueryable<RawDocument> oracle = Session(SqlDialect.Oracle).Query<RawDocument>();
        Assert.EndsWith(" WHERE (JSON_VALUE(t.\"Spec\", '$[$k]' PASSING :p0 AS \"k\") = :p1)", oracle.Where(r => r.Spec.RootElement.GetProperty(key).GetString() == "x").ToSql(), StringComparison.Ordinal);
        Assert.EndsWith(" WHERE (JSON_VALUE(t.\"Spec\", '$[$k]' PASSING :p0 AS \"k\" RETURNING NUMBER) > :p1)", oracle.Where(r => r.Spec.RootElement.GetProperty(key).GetInt32() > 3).ToSql(), StringComparison.Ordinal);
        Assert.EndsWith(" WHERE (JSON_VALUE(JSON_QUERY(t.\"Spec\", '$.Author'), '$[$k]' PASSING :p0 AS \"k\") = :p1)", oracle.Where(r => r.Spec.RootElement.GetProperty("Author").GetProperty(key).GetString() == "x").ToSql(), StringComparison.Ordinal);
        Assert.Equal(
            Session(SqlDialect.Oracle).Query<RawDocument>().Where((r, k) => r.Spec.RootElement.GetProperty(k).GetString() == "x", key).ToSql(),
            oracle.Where(r => r.Spec.RootElement.GetProperty(key).GetString() == "x").ToSql());
        IQueryable<LabelledDocument> labelled = Session(SqlDialect.Oracle).Query<LabelledDocument>();
        Assert.EndsWith(" WHERE (JSON_EXISTS(t.\"Spec\", '$[$k]' PASSING :p0 AS \"k\"))", labelled.Where(d => d.Spec.ContainsKey(key)).ToSql(), StringComparison.Ordinal);

        // A constant key that is a plain name is the literal path a member's name is: Oracle renders it, on both paths.
        Assert.EndsWith(" WHERE (JSON_VALUE(t.\"Spec\", '$.Title') = :p0)", oracle.Where(r => r.Spec.RootElement.GetProperty("Title").GetString() == "x").ToSql(), StringComparison.Ordinal);
        Assert.EndsWith(" WHERE (JSON_VALUE(t.\"Spec\", '$.Title') = :p0)", Session(SqlDialect.Oracle).Query<RawDocument>().Where(r => r.Spec.RootElement.GetProperty("Title").GetString() == "x").ToSql(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_constant_key_that_is_not_a_plain_name_is_a_value()
    {
        IQueryable<RawDocument> postgres = Session(SqlDialect.PostgreSql).Query<RawDocument>();
        Assert.EndsWith(" WHERE ((t.\"Spec\" ->> @p0) = @p1)", postgres.Where(r => r.Spec.RootElement.GetProperty("full name").GetString() == "x").ToSql(), StringComparison.Ordinal);
        Assert.EndsWith(" WHERE ((t.\"Spec\" ->> @p0) = @p1)", Session(SqlDialect.PostgreSql).Query<RawDocument>().Where(r => r.Spec.RootElement.GetProperty("full name").GetString() == "x").ToSql(), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public async Task A_key_filters_sorts_and_projects_the_rows_that_hold_it(SqlDialect dialect)
    {
        if (dialect != SqlDialect.Sqlite && databases.DockerUnavailable is not null)
            return;
        using var session = databases.Session(dialect);
        using var transaction = session.BeginTransaction();
        var batch = Guid.NewGuid().ToString("N")[..8];
        foreach (var (suffix, json) in new[]
                 {
                     ("a", """{"Title":"Beta","Pages":42,"Author":{"full_name":"Ada"}}"""),
                     ("b", """{"Title":"Alpha","Pages":7}"""),
                     ("c", """{"Pages":100}"""),
                 })
        {
            using var spec = JsonDocument.Parse(json);
            await session.InsertAsync(new RawDocument { Id = Guid.NewGuid(), Name = batch + "-" + suffix, Spec = spec });
        }

        var prefix = batch + "-%";
        var (title, pages, author, name) = ("Title", "Pages", "Author", "full_name");

        // Compiled chains: the key is the argument.
        Assert.Equal([batch + "-b"], await session.Query<RawDocument>().Where((r, a) => Sql.Like(r.Name, a.prefix) && r.Spec.RootElement.GetProperty(a.title).GetString() == "Alpha", (prefix, title)).Select(r => r.Name).ToListAsync());
        Assert.Equal([batch + "-a", batch + "-c"], await session.Query<RawDocument>().Where((r, a) => Sql.Like(r.Name, a.prefix) && r.Spec.RootElement.GetProperty(a.pages).GetInt32() > 10, (prefix, pages)).OrderBy(r => r.Name).Select(r => r.Name).ToListAsync());

        // The runtime path: the key captured, as a grid's field is.
        IQueryable<RawDocument> rows = session.Query<RawDocument>();
        Assert.Equal([batch + "-b", batch + "-a"], await rows.Where(r => Sql.Like(r.Name, prefix) && r.Spec.RootElement.GetProperty(title).GetString() != null).OrderBy(r => r.Spec.RootElement.GetProperty(title).GetString()).Select(r => r.Name).ToListAsync());
        Assert.Equal([batch + "-a"], await rows.Where(r => Sql.Like(r.Name, prefix) && r.Spec.RootElement.GetProperty(author).GetProperty(name).GetString() == "Ada").Select(r => r.Name).ToListAsync());
        Assert.Equal(1, await rows.Where(r => Sql.Like(r.Name, prefix) && r.Spec.RootElement.GetProperty(title).GetString() == null).CountAsync()); // the row without the key
        Assert.Equal([42, 7, 100], await rows.Where(r => Sql.Like(r.Name, prefix)).OrderBy(r => r.Name).Select(r => r.Spec.RootElement.GetProperty(pages).GetInt32()).ToListAsync());
        var shaped = await session.Query<RawDocument>().Where((r, p) => Sql.Like(r.Name, p), prefix).OrderBy(r => r.Name).Select(r => new { r.Name, Pages = r.Spec.RootElement.GetProperty("Pages").GetInt32() }).ToListAsync();
        Assert.Equal([42, 7, 100], shaped.Select(s => s.Pages)); // compiled: a constant key, the literal path

        // A dictionary column: the indexer and ContainsKey.
        IQueryable<LabelledDocument> labelled = session.Query<LabelledDocument>();
        Assert.Equal(1, await labelled.Where(d => Sql.Like(d.Name, prefix) && d.Spec[title] == "Beta").CountAsync());
        Assert.Equal(2, await labelled.Where(d => Sql.Like(d.Name, prefix) && d.Spec.ContainsKey(title)).CountAsync());

        // A grid: a key filtered and sorted, the page and the total; a key of text compared without case, as the grid's other text.
        var page = await session.Query<RawDocument>().Where((r, p) => Sql.Like(r.Name, p), prefix)
            .ShapeAsync(SqlShape.FromDevExtreme("[\"Spec.Pages\", \">\", 10]", "[{\"selector\":\"Spec.Pages\",\"desc\":true}]", take: 1, requireTotalCount: true, jsonKinds: new Dictionary<string, SqlParamKind> { ["Spec.Pages"] = SqlParamKind.Int32 }));
        Assert.Equal([batch + "-c"], page.Rows.Select(r => r.Name));
        Assert.Equal(2, page.TotalCount);
        var byTitle = await session.Query<RawDocument>().Where((r, p) => Sql.Like(r.Name, p), prefix).ShapeAsync(SqlShape.FromDevExtreme("[\"Spec.Title\", \"=\", \"beta\"]", null, requireTotalCount: true));
        Assert.Equal([batch + "-a"], byTitle.Rows.Select(r => r.Name));
        Assert.Equal(1, byTitle.TotalCount);
        await Assert.ThrowsAsync<SqlShapeException>(async () => await session.Query<RawDocument>().Where((r, p) => Sql.Like(r.Name, p), prefix).ShapeAsync(SqlShape.FromDevExtreme("[\"Name.Title\", \"=\", \"x\"]", null)));

        transaction.Rollback();
    }
}
