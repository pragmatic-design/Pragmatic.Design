using Pragmatic.Persistence.Documents.Mongo;
using Pragmatic.Persistence.Documents.Mongo.Bson;
using Pragmatic.Testing.Assertions;
using Showcase.IntegrationTests.Infrastructure;
using Xunit.Abstractions;

namespace Showcase.IntegrationTests.CrossCutting;

/// <summary>
///     The wildcard index the documents schema declares on a <c>[HasCustomFields]</c> entity (#1149): the host creates it at start, and one grid
///     page on a custom field — the tenant, the live documents, a number at a key, sorted by it — reads through it. Measured on the same query
///     with and without it (a <c>$natural</c> hint is the collection scan the planner falls back to with no index on the key): the documents
///     examined, which the store reports and which does not depend on the machine, and the time, written to the output only.
/// </summary>
public class ACustomFieldGridPageUsesTheWildcardIndexTests(PostgresFixture fixture, ITestOutputHelper output) : IntegrationTestBase(fixture)
{
    private const string Collection = "Properties";
    private const string IndexName = "IX_Properties_CustomFields_Wildcard";
    private const int Documents = 3000;
    private const int PageSize = 50;

    [Fact]
    public async Task TheHostCreatesTheIndex_AndAGridPageExaminesOnlyItsRows()
    {
        var client = new MongoClient(Fixture.AppConnectionString);
        await using var _ = client.ConfigureAwait(false);
        var database = MongoSettings.Parse(Fixture.AppConnectionString).Database!;

        (await IndexNamesAsync(client, database)).Should().Contain(IndexName);

        var tenant = $"cf-ix-{Guid.NewGuid():N}"[..20];
        var key = $"weight{Guid.NewGuid():N}"[..14];
        await client.RunCommandAsync(database, w =>
        {
            w.Write("insert", Collection);
            w.StartArray("documents");
            for (var i = 0; i < Documents; i++)
            {
                w.StartDocument(i);
                w.Write("_id", Guid.NewGuid());
                w.Write("TenantId", tenant);
                w.Write("Code", $"CF{i:D5}");
                w.Write("IsDeleted", false);
                w.StartDocument("CustomFields");
                w.Write(key, (double)i);
                w.EndDocument();
                w.EndDocument();
            }

            w.EndArray();
        });

        try
        {
            // The last page's worth of values: the rows the page shows are PageSize of Documents.
            var from = Documents - PageSize;
            var indexed = await ExplainAsync(client, database, tenant, key, from, collectionScan: false);
            var scanned = await ExplainAsync(client, database, tenant, key, from, collectionScan: true);
            output.WriteLine($"{Documents} documents, a page of {PageSize}: with the index {indexed.Examined} examined in {indexed.Millis} ms, "
                             + $"without it {scanned.Examined} examined in {scanned.Millis} ms");

            indexed.Returned.Should().Be(PageSize);
            scanned.Returned.Should().Be(PageSize);
            indexed.Examined.Should().Be(PageSize, "the planner reads the page through the wildcard index, one document per row");
            scanned.Examined.Should().BeGreaterThanOrEqualTo(Documents, "the control: without the index every document is read");
        }
        finally
        {
            await client.RunCommandAsync(database, w =>
            {
                w.Write("delete", Collection);
                w.StartArray("deletes");
                w.StartDocument(0);
                w.StartDocument("q");
                w.Write("TenantId", tenant);
                w.EndDocument();
                w.Write("limit", 0);
                w.EndDocument();
                w.EndArray();
            });
        }
    }

    private static async Task<List<string>> IndexNamesAsync(MongoClient client, string database)
    {
        var names = new List<string>();
        var reply = await client.RunCommandAsync(database, w => w.Write("listIndexes", Collection));
        var cursor = client.Cursor(database, reply);
        await using (((IAsyncDisposable)cursor).ConfigureAwait(false))
        {
            await foreach (var index in cursor.WithCancellation(default).ConfigureAwait(false))
            {
                if (index.TryGetString("name", out var name))
                    names.Add(name);
            }
        }

        return names;
    }

    /// <summary>The grid page's query, as the documents engine writes it for a number custom field, explained with its execution statistics.</summary>
    private static async Task<(long Returned, long Examined, long Millis)> ExplainAsync(MongoClient client, string database, string tenant, string key,
        int from, bool collectionScan)
    {
        var reply = await client.RunCommandAsync(database, w =>
        {
            w.StartDocument("explain");
            w.Write("find", Collection);
            w.StartDocument("filter");
            w.Write("TenantId", tenant);
            w.Write("IsDeleted", false);
            w.StartDocument("CustomFields." + key);
            w.Write("$gte", (double)from);
            w.EndDocument();
            w.EndDocument();
            w.StartDocument("sort");
            w.Write("CustomFields." + key, 1);
            w.EndDocument();
            w.Write("limit", PageSize);
            if (collectionScan)
            {
                w.StartDocument("hint");
                w.Write("$natural", 1);
                w.EndDocument();
            }

            w.EndDocument();
            w.Write("verbosity", "executionStats");
        });

        reply.TryGetDocument("executionStats", out var stats).Should().BeTrue();
        stats.TryGetInt64("nReturned", out var returned).Should().BeTrue();
        stats.TryGetInt64("totalDocsExamined", out var examined).Should().BeTrue();
        stats.TryGetInt64("executionTimeMillis", out var millis).Should().BeTrue();
        return (returned, examined, millis);
    }
}
