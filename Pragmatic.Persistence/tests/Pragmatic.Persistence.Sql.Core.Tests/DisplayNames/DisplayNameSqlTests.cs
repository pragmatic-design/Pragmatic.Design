using System.Globalization;
using Pragmatic.Persistence.Sql.Functions;
using Xunit;

namespace Pragmatic.Persistence.Sql.Core.Tests.DisplayNames;

/// <summary>
///     <see cref="SqlDisplayName" /> on each dialect (#1136): the name composed in the database from the pattern that applies to a row, written by
///     batches of keys with no row read, and kept by triggers when a parent or the children a token reads change by hand-written SQL.
/// </summary>
[Collection("databases")]
public class DisplayNameSqlTests(TestDatabases databases)
{
    public static TheoryData<SqlDialect> Dialects => [SqlDialect.Sqlite, SqlDialect.PostgreSql, SqlDialect.SqlServer, SqlDialect.MySql, SqlDialect.Oracle];

    [Theory]
    [MemberData(nameof(Dialects))]
    public async Task A_recompute_writes_each_rows_name_from_its_pattern_in_batches_of_keys(SqlDialect dialect)
    {
        if (dialect != SqlDialect.Sqlite && databases.DockerUnavailable is not null)
            return;
        await using var connection = databases.Open(dialect);
        var schema = new DisplayNameSchema(dialect, connection);
        var map = schema.Map("""[{"t":"Code"},{"l":"\u0021"}]""");
        await schema.CreateAsync();
        try
        {
            await SeedAsync(schema);

            var statements = await RecomputeAsync(schema, dialect, map, "'t1'");
            var names = await schema.NamesAsync();

            // The category's pattern in English, the type's in Italian, where the category has none in that language.
            Assert.Equal(new Dictionary<string, string> { ["en"] = "X:A1 #2", ["it"] = "A1/Acme IT 2024-01-02" }, names[1]);
            // No pattern for its category: the type's; a customer with no Italian name reads the default culture's; a custom field by its id.
            Assert.Equal(new Dictionary<string, string> { ["en"] = "B2 - Bolt (2025) #0 south", ["it"] = "B2/Bolt 2025-03-04" }, names[2]);
            // No category, no year, no date, no custom field: the type's patterns, the missing values written as nothing.
            Assert.Equal(new Dictionary<string, string> { ["en"] = "C3 - Acme () #0 ", ["it"] = "C3/Acme IT " }, names[3]);
            Assert.Empty(names[4]); // another tenant's row: outside the recompute
            Assert.Equal(3, statements.Count(s => s.StartsWith("UPDATE", StringComparison.Ordinal))); // 3 rows in batches of 1 key
            // What is read back is each batch's last key, a single value: never a row.
            Assert.All(statements.Where(s => s.StartsWith("SELECT", StringComparison.Ordinal)),
                s => Assert.Contains($"AS {schema.Q("Value")} FROM (", s, StringComparison.Ordinal));

            // A tenant with no pattern: the attribute's, in the default culture; without one, the key.
            await RecomputeAsync(schema, dialect, map, "'t2'");
            Assert.Equal(new Dictionary<string, string> { ["en"] = "D4!" }, (await schema.NamesAsync())[4]);
            await RecomputeAsync(schema, dialect, schema.Map(), "'t2'");
            Assert.Equal(new Dictionary<string, string> { ["en"] = "4" }, (await schema.NamesAsync())[4]);
        }
        finally
        {
            await schema.DropAsync(map);
        }
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public async Task A_parent_renamed_or_a_child_added_moved_and_removed_by_hand_rewrites_the_names_through_the_triggers(SqlDialect dialect)
    {
        if (dialect != SqlDialect.Sqlite && databases.DockerUnavailable is not null)
            return;
        await using var connection = databases.Open(dialect);
        var schema = new DisplayNameSchema(dialect, connection);
        var map = schema.Map();
        await schema.CreateAsync();
        try
        {
            await SeedAsync(schema);
            foreach (var statement in SqlDisplayName.Triggers(dialect, map, "en"))
                await schema.ExecAsync(statement);
            await RecomputeAsync(schema, dialect, map, "'t1'");

            await schema.ExecAsync($"UPDATE {schema.Q(schema.Customers)} SET {schema.Q("Name")} = '{{\"en\":\"Apex\",\"it\":\"Apex IT\"}}' WHERE {schema.Q("Id")} = 1");
            var names = await schema.NamesAsync();
            Assert.Equal("A1/Apex IT 2024-01-02", names[1]["it"]);
            Assert.Equal("C3 - Apex () #0 ", names[3]["en"]);
            Assert.Equal("B2 - Bolt (2025) #0 south", names[2]["en"]); // another customer's order: untouched

            await schema.ExecAsync($"UPDATE {schema.Q(schema.Customers)} SET {schema.Q("Code")} = 'K' WHERE {schema.Q("Id")} = 2"); // a column no token on Name reads
            await schema.LineAsync(30, 2);
            Assert.Equal("B2 - Bolt (2025) #1 south", (await schema.NamesAsync())[2]["en"]);

            await schema.ExecAsync($"UPDATE {schema.Q(schema.Lines)} SET {schema.Q("OrderId")} = 2 WHERE {schema.Q("Id")} = 10");
            names = await schema.NamesAsync();
            Assert.Equal("X:A1 #1", names[1]["en"]);
            Assert.Equal("B2 - Bolt (2025) #2 south", names[2]["en"]);

            await schema.ExecAsync($"DELETE FROM {schema.Q(schema.Lines)} WHERE {schema.Q("OrderId")} = 2");
            Assert.Equal("B2 - Bolt (2025) #0 south", (await schema.NamesAsync())[2]["en"]);
        }
        finally
        {
            await schema.DropAsync(map);
        }
    }

    /// <summary>Three orders of tenant t1 and one of t2, two lines on the first, and t1's patterns: per type in two languages, per category in one.</summary>
    private static async Task SeedAsync(DisplayNameSchema schema)
    {
        await schema.CustomerAsync(1, "AC", """{"en":"Acme","it":"Acme IT"}""");
        await schema.CustomerAsync(2, "BO", """{"en":"Bolt"}""");
        await schema.OrderAsync(1, "t1", "A1", 2024, "2024-01-02", "X", 1, """{"region":"north"}""");
        await schema.OrderAsync(2, "t1", "B2", 2025, "2025-03-04", "Y", 2, """{"region":"south"}""");
        await schema.OrderAsync(3, "t1", "C3", null, null, null, 1, "{}");
        await schema.OrderAsync(4, "t2", "D4", 2026, null, null, 2, "{}");
        await schema.LineAsync(10, 1);
        await schema.LineAsync(11, 1);
        // @Code - @Customer.Name (@Year) #@Lines.Count @{CustomFields.region}
        await schema.PatternAsync("t1", null, "en",
            """[{"t":"Code"},{"l":" \u002d "},{"t":"Customer.Name"},{"l":" ("},{"t":"Year"},{"l":") #"},{"t":"Lines.Count"},{"l":" "},{"t":"CustomFields.region"}]""");
        // @Code/@Customer.Name @Placed
        await schema.PatternAsync("t1", null, "it", """[{"t":"Code"},{"l":"/"},{"t":"Customer.Name"},{"l":" "},{"t":"Placed"}]""");
        // X:@Code #@Lines.Count
        await schema.PatternAsync("t1", "x", "en", """[{"l":"X:"},{"t":"Code"},{"l":" #"},{"t":"Lines.Count"}]""");
    }

    /// <summary>The job's loop over <paramref name="tenant" />'s rows, one key per batch; the statements it sent, in order.</summary>
    private static async Task<List<string>> RecomputeAsync(DisplayNameSchema schema, SqlDialect dialect, SqlDisplayNameMap map, string tenant)
    {
        var sent = new List<string>();
        string? after = null;
        while (true)
        {
            var keys = SqlDisplayName.BatchKeys(dialect, map, tenant, null, after, "1");
            var end = SqlDisplayName.BatchEnd(dialect, map, keys);
            sent.Add(end);
            if (await schema.ScalarAsync(end) is not { } last)
                return sent;
            var update = SqlDisplayName.UpdateBatch(dialect, map, "en", keys);
            sent.Add(update);
            await schema.ExecAsync(update);
            after = Convert.ToString(last, CultureInfo.InvariantCulture);
        }
    }
}
