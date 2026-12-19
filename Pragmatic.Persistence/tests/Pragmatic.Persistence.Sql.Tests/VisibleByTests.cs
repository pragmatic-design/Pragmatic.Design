using Pragmatic.Identity;
using Pragmatic.MultiTenancy;
using Pragmatic.Persistence.Query.Filters;
using Pragmatic.Persistence.Sql;
using Pragmatic.Persistence.Visibility;
using Xunit;

namespace PragmaticEntities.Tests;

/// <summary>
///     <c>[VisibleBy]</c> on the five databases (#1143): a work order is the caller's when its team is among theirs and its region is among
///     theirs or empty. PostgreSQL binds each dimension's ids as one array (<c>= ANY</c>); the other databases expand them into a list per call,
///     <c>NULL</c> for none, which no value equals.
/// </summary>
/// <remarks>The rows: A (north, team 1), B (south, team 1), C (no region, team 1), D (north, team 2).</remarks>
[Collection("pragmatic databases")]
public class VisibleByTests(PragmaticDatabases databases)
{
    private static readonly Guid North = Guid.Parse("0d3c1f10-0000-4000-8000-000000000001");
    private static readonly Guid South = Guid.Parse("0d3c1f10-0000-4000-8000-000000000002");

    private readonly IQueryFilterToggle _toggle = new QueryFilterToggle();

    private async Task<SqlSession> Seeded(SqlDialect dialect, Guid[] regions, int[] teams, string[]? permissions = null)
    {
        var user = new TestUser("anna", permissions);
        var caller = new CallerVisibility(user, _toggle, resolver: new FixedDimensions(regions, teams),
            sources: [new VisibilityDimensionSource<Region, Guid>(typeof(Region).FullName!), new VisibilityDimensionSource<Team, int>(typeof(Team).FullName!)]);
        var session = await databases.SessionAsync(dialect, new PragmaticSqlFilters(user, new TenantScope(), new TestScopes(), _toggle, callerVisibility: caller));
        using (_toggle.UseMode(FilterMode.Raw))
        {
            foreach (var (code, region, team) in new[] { ("A", (Guid?)North, 1), ("B", South, 1), ("C", null, 1), ("D", North, 2) })
                await session.InsertAsync(new WorkOrder { Code = code, RegionId = region, TeamId = team });
        }

        return session;
    }

    private static Task<List<string>> Codes(SqlSession session) => session.Query<WorkOrder>().OrderBy(w => w.Code).Select(w => w.Code).ToListAsync().AsTask();

    [Theory]
    [MemberData(nameof(PragmaticDatabases.Dialects), MemberType = typeof(PragmaticDatabases))]
    public async Task A_caller_sees_the_rows_of_their_regions_and_teams_and_the_rows_of_no_region(SqlDialect dialect)
    {
        using var session = await Seeded(dialect, [North, Guid.NewGuid()], [1]);
        Assert.Equal(["A", "C"], await Codes(session)); // north and no region, team 1; not south, not team 2
        Assert.Equal(2, await session.Query<WorkOrder>().CountAsync()); // the count is of the rows they see
    }

    [Theory]
    [MemberData(nameof(PragmaticDatabases.Dialects), MemberType = typeof(PragmaticDatabases))]
    public async Task A_caller_of_no_region_sees_only_the_rows_of_no_region(SqlDialect dialect)
    {
        using var session = await Seeded(dialect, [], [1]);
        Assert.Equal(["C"], await Codes(session));
    }

    [Theory]
    [MemberData(nameof(PragmaticDatabases.Dialects), MemberType = typeof(PragmaticDatabases))]
    public async Task View_all_lifts_the_rule(SqlDialect dialect)
    {
        using var session = await Seeded(dialect, [], [], ["work-order.view-all"]);
        Assert.Equal(["A", "B", "C", "D"], await Codes(session));
    }

    /// <summary>The caller's ids of each dimension, as the test sets them: in place of the claims, which the test user has none of.</summary>
    private sealed class FixedDimensions(Guid[] regions, int[] teams) : IVisibilityDimensionResolver
    {
        public TKey[] Resolve<TDimension, TKey>(ICurrentUser user)
            where TDimension : IVisibilityDimension<TKey>
            where TKey : IParsable<TKey>
            => typeof(TDimension) == typeof(Region) ? (TKey[])(object)regions : (TKey[])(object)teams;
    }
}
