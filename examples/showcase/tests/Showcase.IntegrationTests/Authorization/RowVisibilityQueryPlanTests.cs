using System.Data.Common;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Pragmatic.Identity;
using Pragmatic.Testing.Assertions;
using Showcase.Catalog.Entities;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.Authorization;

/// <summary>
///     The plan PostgreSQL makes of a query filtered by the caller's dimensions (#1143): the generated filter compares each dimension's
///     column with the caller's ids as one parameter, and the generated index on the column serves it.
/// </summary>
/// <remarks>
///     <para>
///         Twenty thousand rows over fifty organizations, of which the caller works for one: the rows they see are a fiftieth of the table,
///         which a planner reads through the index rather than by a scan, provided the predicate is one an index can serve. A filter that
///         loaded the caller's rows by anything else, a function of the column or a join to a table of grants, would scan.
///     </para>
///     <para>
///         The query is EF Core's own: the command the context builds for <c>Set&lt;ServiceRequest&gt;()</c>, with the caller's ids bound,
///         explained as it is sent. The caller is built from claims in a scope, so the context is the one the host resolves, with the
///         <c>CallerVisibility</c> the generated registration provides.
///     </para>
/// </remarks>
public class RowVisibilityQueryPlanTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    private const int Rows = 20_000;

    [Fact]
    public async Task AQueryOfTheCallersRows_IsServedByTheIndexOnADimension_NotByAScan()
    {
        var organizations = Enumerable.Range(0, 50).Select(_ => Guid.NewGuid()).ToArray();
        var department = Guid.NewGuid();
        var sites = Enumerable.Range(0, 100).Select(_ => Guid.NewGuid()).ToArray();
        await SeedAsync(organizations, sites, department);

        using var scope = Services.CreateScope();
        // Row i belongs to organization i % 50 and site i % 100: the caller's organization 7 holds the rows of sites 7 and 57.
        ActAs(scope, organizations[7], sites[7], department);
        var context = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();

        var query = context.Set<ServiceRequest>().Select(r => r.Subject);
        (await query.CountAsync()).Should().BeGreaterThan(0, "the caller sees rows of their organization, of their site or of none");
        var plan = await ExplainAsync(query.CreateDbCommand());

        plan.Should().NotContain("Seq Scan on \"ServiceRequests\"", "a query of a fiftieth of the table is served by an index");
        plan.Should().Contain("IX_ServiceRequests_", "the generator declares an index on each dimension's column");
    }

    private async Task SeedAsync(Guid[] organizations, Guid[] sites, Guid department)
    {
        await using var connection = new NpgsqlConnection(Fixture.AppConnectionString);
        await connection.OpenAsync();
        await using (var insert = connection.CreateCommand())
        {
            // A row in ten has no site; the others are spread over the sites and the organizations.
            insert.CommandText = """
                INSERT INTO "ServiceRequests" ("PersistenceId", "Subject", "OrganizationId", "SiteId", "DepartmentId")
                SELECT gen_random_uuid(), 'request ' || i, (@organizations)[1 + i % 50],
                       CASE WHEN i % 10 = 0 THEN NULL ELSE (@sites)[1 + i % 100] END, @department
                FROM generate_series(1, @rows) AS i
                """;
            insert.Parameters.AddWithValue("organizations", organizations);
            insert.Parameters.AddWithValue("sites", sites);
            insert.Parameters.AddWithValue("department", department);
            insert.Parameters.AddWithValue("rows", Rows);
            await insert.ExecuteNonQueryAsync();
        }

        await using var analyze = connection.CreateCommand();
        analyze.CommandText = "ANALYZE \"ServiceRequests\"";
        await analyze.ExecuteNonQueryAsync();
    }

    private static void ActAs(IServiceScope scope, Guid organization, Guid site, Guid department)
    {
        var options = scope.ServiceProvider.GetRequiredService<IOptions<IdentityOptions>>().Value;
        Claim[] claims =
        [
            new(options.UserIdClaimType, $"planner-{Guid.NewGuid():N}"),
            new("organization", organization.ToString()),
            new("site", site.ToString()),
            new("department", department.ToString()),
        ];
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
        {
            RequestServices = scope.ServiceProvider,
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "RowVisibilityPlanTest")),
        };
    }

    private static async Task<string> ExplainAsync(DbCommand command)
    {
        command.CommandText = "EXPLAIN " + command.CommandText;
        if (command.Connection!.State != System.Data.ConnectionState.Open)
            await command.Connection.OpenAsync();

        var lines = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            lines.Add(reader.GetString(0));
        return string.Join('\n', lines);
    }
}
