using System.Data.Common;
using Pragmatic.MultiTenancy;
using Pragmatic.Persistence.Query.Filters;
using Pragmatic.Persistence.Sql;
using Xunit;

namespace PragmaticEntities.Tests;

/// <summary>
///     <c>[Relation.ManyToOne&lt;Harbour&gt;(ToLogicKey = true)]</c> on the five databases (#1174): the mooring holds the harbour's code, the
///     database refuses a code no harbour has, and the navigation is read through the code by each path: a filter on it, a projection of it and
///     an <c>Include</c>.
/// </summary>
[Collection("pragmatic databases")]
public class ARelationToTheLogicKeyTests(PragmaticDatabases databases)
{
    private readonly IQueryFilterToggle _toggle = new QueryFilterToggle();

    [Theory]
    [MemberData(nameof(PragmaticDatabases.Dialects), MemberType = typeof(PragmaticDatabases))]
    public async Task A_code_no_harbour_has_is_refused_by_the_database(SqlDialect dialect)
    {
        using var session = await SessionAsync(dialect);
        var mooring = new Mooring { Berth = "B-1" };
        mooring.SetHarbourCode("nowhere-" + Guid.NewGuid().ToString("N")[..8]);

        await Assert.ThrowsAnyAsync<DbException>(() => session.InsertAsync(mooring));
    }

    [Theory]
    [MemberData(nameof(PragmaticDatabases.Dialects), MemberType = typeof(PragmaticDatabases))]
    public async Task A_known_code_is_written_and_reached_through_the_navigation(SqlDialect dialect)
    {
        using var session = await SessionAsync(dialect);
        var code = "h" + Guid.NewGuid().ToString("N")[..8];
        await session.InsertAsync(new Harbour { Code = code, Name = "Genova" });
        var mooring = new Mooring { Berth = code + "-B1" };
        mooring.SetHarbourCode(code);
        await session.InsertAsync(mooring);

        var projected = await session.Query<Mooring>().Where((m, c) => m.Harbour.Code == c, code).Select(m => new { m.Berth, Harbour = m.Harbour.Name }).SingleAsync();
        var included = await session.Query<Mooring>().Include(m => m.Harbour).Where((m, c) => m.HarbourCode == c, code).SingleAsync();

        Assert.Equal((code + "-B1", "Genova"), (projected.Berth, projected.Harbour));
        Assert.Equal(code, included.HarbourCode);
        Assert.Equal("Genova", included.Harbour.Name);
    }

    /// <summary>
    ///     The runtime map says what the schema says: the foreign key column refers to the code, not to the harbour's key. The runtime path joins
    ///     through it; it refuses a Pragmatic entity today (<c>SqlEntityMap.RowPredicate</c>), so the map is what can be checked.
    /// </summary>
    [Fact]
    public void The_runtime_map_joins_on_the_code()
    {
        var navigation = global::Pragmatic.Persistence.Sql.Schema.SqlEntityMap<Mooring>.Current.Navigation(nameof(Mooring.Harbour))!;

        Assert.Equal(["HarbourCode"], navigation.ForeignKeyColumns);
        Assert.Equal(["Code"], navigation.ReferencedColumns!);
    }

    private Task<SqlSession> SessionAsync(SqlDialect dialect)
        => databases.SessionAsync(dialect, new PragmaticSqlFilters(new TestUser("anna"), new TenantScope(), new TestScopes(), _toggle));
}
