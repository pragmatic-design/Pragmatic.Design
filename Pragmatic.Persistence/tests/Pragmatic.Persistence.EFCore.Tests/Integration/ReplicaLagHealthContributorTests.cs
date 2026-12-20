using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.ControlPlane;
using Pragmatic.Persistence.Connections;
using Pragmatic.Persistence.EFCore.Connections;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Persistence.EFCore.Tests.Integration;

/// <summary>
///     The health of a database's read connection (#1146), on a real PostgreSQL. The primary names a database that does not exist: a check
///     that answers went to the read connection.
/// </summary>
[Trait("Category", "Testcontainers")]
public class ReplicaLagHealthContributorTests(PostgresContainerFixture fixture) : IClassFixture<PostgresContainerFixture>
{
    private string Absent => new global::Npgsql.NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = "absent_" + Guid.NewGuid().ToString("N") }.ConnectionString;

    /// <summary>The contributor over a context of <paramref name="provider" /> whose database's read connection is <paramref name="read" />.</summary>
    internal static ReplicaLagHealthContributor Contributor(string primary, string? read, Action<DbContextOptionsBuilder, string> provider, TimeSpan? maxLag = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:App"] = primary, ["ConnectionStrings:App:Read"] = read })
            .Build());
        services.AddReadConnection("ConnectionStrings:App", "ConnectionStrings:App:Read");
        services.AddScoped(sp =>
        {
            var options = new DbContextOptionsBuilder();
            provider(options, primary);
            options.AddInterceptors(sp.GetServices<IInterceptor>());
            return new DbContext(options.Options);
        });

        var root = services.BuildServiceProvider();
        return new ReplicaLagHealthContributor("AppDatabase", root.GetRequiredService<IServiceScopeFactory>(),
            static (scope, ct) => EfReplicaLag.ProbeAsync(scope, scope.GetRequiredService<DbContext>(), ct))
        {
            MaxLag = maxLag ?? TimeSpan.FromSeconds(30),
        };
    }

    private static void Postgres(DbContextOptionsBuilder options, string primary) => options.UseNpgsql(primary);

    [Fact]
    public async Task OnAReadConnectionThatIsNoStandby_TheLagIsZero_AndTheCheckWentToIt()
    {
        var report = await Contributor(Absent, fixture.ConnectionString, Postgres).CheckAsync();

        report.Status.Should().Be(ContributorHealthStatus.Healthy, report.Message);
        report.Message.Should().Be("The read connection of 'AppDatabase' is 0 s behind");
        report.Data!["lagSeconds"].Should().Be(0d);
    }

    [Fact]
    public async Task OverTheLimit_TheReadConnectionIsDegraded()
    {
        var report = await Contributor(Absent, fixture.ConnectionString, Postgres, maxLag: TimeSpan.FromSeconds(-1)).CheckAsync();

        report.Status.Should().Be(ContributorHealthStatus.Degraded, report.Message);
        report.Data!["lagSeconds"].Should().Be(0d);
    }

    [Fact]
    public async Task AReadConnectionThatDoesNotAnswer_IsUnhealthy_WithoutItsConnectionString()
    {
        var read = Absent;
        var report = await Contributor(fixture.ConnectionString, read, Postgres).CheckAsync();

        report.Status.Should().Be(ContributorHealthStatus.Unhealthy, report.Message);
        report.Message.Should().StartWith("The read connection of 'AppDatabase' is unreachable (");
        report.Message.Should().NotContain(read);
    }

    [Fact]
    public async Task WithNoReadConnectionSet_TheReadsUseThePrimary()
    {
        var report = await Contributor(fixture.ConnectionString, read: null, Postgres).CheckAsync();

        report.Status.Should().Be(ContributorHealthStatus.Healthy);
        report.Message.Should().Be("'AppDatabase' has no read connection set: its reads use the primary");
    }

    [Fact]
    public async Task OnAProviderThatCannotSay_TheLagIsNotMeasurable()
    {
        var report = await Contributor("Data Source=primary;Mode=Memory;Cache=Shared", "Data Source=replica;Mode=Memory;Cache=Shared",
            static (options, primary) => options.UseSqlite(primary)).CheckAsync();

        report.Status.Should().Be(ContributorHealthStatus.Healthy, report.Message);
        report.Message.Should().Be("The read connection of 'AppDatabase' answered; its lag is not measurable on Microsoft.EntityFrameworkCore.Sqlite");
    }
}
