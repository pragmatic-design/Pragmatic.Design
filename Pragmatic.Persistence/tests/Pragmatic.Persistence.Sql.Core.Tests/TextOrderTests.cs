using Pragmatic.Persistence.Workload;
using Xunit;

namespace Pragmatic.Persistence.Sql.Core.Tests;

/// <summary>
///     <c>string.Compare(a, b)</c> and <c>a.CompareTo(b)</c> against zero, the way C# orders text: a relational comparison of the two
///     operands in SQL, by the column's collation; ignoring case where the <c>StringComparison</c> asks for it, as LIKE already does.
/// </summary>
[Collection("databases")]
public class TextOrderTests(TestDatabases databases)
{
    public static TheoryData<SqlDialect> Dialects => [SqlDialect.Sqlite, SqlDialect.PostgreSql, SqlDialect.SqlServer, SqlDialect.MySql, SqlDialect.Oracle];

    private static SqlSession Session(SqlDialect dialect) => new(new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"), dialect);

    [Fact]
    public void A_comparison_against_zero_is_the_relational_operator_on_the_operands()
    {
        var s = Session(SqlDialect.PostgreSql);
        Assert.EndsWith("WHERE (t.\"Number\" > @p0)", s.Query<Order>().Where(o => string.Compare(o.Number, "ORD-105000") > 0).ToSql(), StringComparison.Ordinal);
        Assert.EndsWith("WHERE (t.\"Number\" <= @p0)", s.Query<Order>().Where(o => o.Number.CompareTo("ORD-105000") <= 0).ToSql(), StringComparison.Ordinal);
        // Zero on the left reads the other way round; == 0 is equality.
        Assert.EndsWith("WHERE (t.\"Number\" < @p0)", s.Query<Order>().Where(o => 0 > string.Compare(o.Number, "ORD-105000")).ToSql(), StringComparison.Ordinal);
        Assert.EndsWith("WHERE (t.\"Number\" = @p0)", s.Query<Order>().Where(o => string.Compare(o.Number, "ORD-105000") == 0).ToSql(), StringComparison.Ordinal);
        Assert.EndsWith(
            "WHERE (LOWER(t.\"Number\") >= LOWER(@p0))",
            s.Query<Order>().Where(o => string.Compare(o.Number, "ord-105000", StringComparison.OrdinalIgnoreCase) >= 0).ToSql(),
            StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Dialects))]
    public void A_comparison_at_runtime_renders_as_the_compiled_chain(SqlDialect dialect)
    {
        var s = Session(dialect);
        Assert.Equal(
            s.Query<Order>().Where(o => string.Compare(o.Number, "ORD-105000") > 0 && 0 >= o.Number.CompareTo("ORD-107000")).ToSql(),
            Across(s.Query<Order>()).Where(o => string.Compare(o.Number, "ORD-105000") > 0 && 0 >= o.Number.CompareTo("ORD-107000")).ToSql());
        Assert.Equal(
            s.Query<Order>().Where(o => string.Compare(o.Number, "ord-105000", StringComparison.OrdinalIgnoreCase) == 0).ToSql(),
            Across(s.Query<Order>()).Where(o => string.Compare(o.Number, "ord-105000", StringComparison.OrdinalIgnoreCase) == 0).ToSql());
    }

    /// <summary>A queryable handed over by another layer: typed IQueryable, so the chain runs on the runtime path.</summary>
    private static IQueryable<T> Across<T>(IQueryable<T> source) => source;

    [Theory]
    [MemberData(nameof(Dialects))]
    public async Task A_comparison_reads_what_the_seed_holds(SqlDialect dialect)
    {
        if (dialect != SqlDialect.Sqlite && databases.DockerUnavailable is not null)
            return;
        var seed = databases.Seed;
        using var session = databases.Session(dialect);
        const string after = "ORD-105000";

        Assert.Equal(seed.Orders.Count(o => string.CompareOrdinal(o.Number, after) > 0), await session.Query<Order>().CountAsync(o => string.Compare(o.Number, after) > 0));
        Assert.Equal(seed.Orders.Count(o => string.CompareOrdinal(o.Number, after) <= 0), await session.Query<Order>().CountAsync(o => o.Number.CompareTo(after) <= 0));
        Assert.Equal(1, await session.Query<Order>().CountAsync(o => string.Compare(o.Number, "ord-105000", StringComparison.OrdinalIgnoreCase) == 0));
    }
}
