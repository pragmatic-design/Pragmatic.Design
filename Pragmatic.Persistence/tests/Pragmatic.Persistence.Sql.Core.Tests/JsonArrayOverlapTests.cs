using Pragmatic.Persistence.Workload;
using Xunit;

namespace Pragmatic.Persistence.Sql.Core.Tests;

/// <summary>
///     <c>d.Spec.Tags.Any(t => list.Contains(t))</c>: a JSON array of values sharing an element with a list of the caller's, an EXISTS over the
///     array's elements with the list as one array parameter on PostgreSQL and expanded elsewhere.
/// </summary>
[Collection("databases")]
public class JsonArrayOverlapTests(TestDatabases databases)
{
    public static TheoryData<SqlDialect> Dialects => [SqlDialect.Sqlite, SqlDialect.PostgreSql, SqlDialect.SqlServer, SqlDialect.MySql, SqlDialect.Oracle];

    private static SqlSession Session(SqlDialect dialect) => new(new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"), dialect);

    [Fact]
    public void A_json_array_against_a_list_is_an_exists_over_its_elements()
    {
        Assert.EndsWith(
            " WHERE (EXISTS (SELECT 1 FROM jsonb_array_elements_text(t.\"Spec\" #> '{Tags}') e WHERE e.value = ANY(@p0)))",
            Session(SqlDialect.PostgreSql).Query<Document>().Where((d, tags) => d.Spec.Tags.Any(t => tags.Contains(t)), new[] { "pdf", "doc" }).ToSql(),
            StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public void A_json_array_against_a_list_at_runtime_renders_as_the_compiled_chain(SqlDialect dialect)
    {
        var s = Session(dialect);
        string[] tags = ["pdf", "doc"];
        IQueryable<Document> composed = s.Query<Document>();
        Assert.Equal(
            s.Query<Document>().Where((d, list) => d.Spec.Tags.Any(t => list.Contains(t)), tags).ToSql(),
            composed.Where(d => d.Spec.Tags.Any(t => tags.Contains(t))).ToSql());
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public async Task A_json_array_against_a_list_reads_the_documents_sharing_a_tag(SqlDialect dialect)
    {
        if (dialect != SqlDialect.Sqlite && databases.DockerUnavailable is not null)
            return;
        using var session = databases.Session(dialect);
        using var transaction = session.BeginTransaction();
        var batch = Guid.NewGuid().ToString("N")[..8];
        await session.InsertManyAsync(
        [
            new Document { Id = Guid.NewGuid(), Name = batch + "-a", Spec = new DocumentSpec { Title = "Alpha", Tags = ["pdf", "v2"], Pages = 42 } },
            new Document { Id = Guid.NewGuid(), Name = batch + "-b", Spec = new DocumentSpec { Title = "Beta", Tags = ["doc"], Pages = 7 } },
            new Document { Id = Guid.NewGuid(), Name = batch + "-c", Spec = new DocumentSpec { Title = "Gamma", Tags = [], Pages = 100 } },
        ]);
        var prefix = batch + "-%";

        Assert.Equal(["Alpha"], await session.Query<Document>().Where((d, a) => Sql.Like(d.Name, a.prefix) && d.Spec.Tags.Any(t => a.tags.Contains(t)), (prefix, tags: new[] { "pdf", "x" })).OrderBy(d => d.Spec.Title).Select(d => d.Spec.Title).ToListAsync());
        Assert.Equal(["Alpha", "Beta"], await session.Query<Document>().Where((d, a) => Sql.Like(d.Name, a.prefix) && d.Spec.Tags.Any(t => a.tags.Contains(t)), (prefix, tags: new[] { "doc", "v2" })).OrderBy(d => d.Spec.Title).Select(d => d.Spec.Title).ToListAsync());
        string[] none = ["zzz"];
        IQueryable<Document> runtime = session.Query<Document>();
        Assert.Equal(0, await runtime.Where(d => Sql.Like(d.Name, prefix) && d.Spec.Tags.Any(t => none.Contains(t))).CountAsync());
        string[] beta = ["doc"];
        Assert.Equal(1, await runtime.Where(d => Sql.Like(d.Name, prefix) && d.Spec.Tags.Any(t => beta.Contains(t))).CountAsync());
        transaction.Rollback();
    }
}
