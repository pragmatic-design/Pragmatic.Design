using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Pragmatic.ControlPlane;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Persistence.EFCore.Tests.Integration;

/// <summary>
///     The replica's lag on SQL Server (#1146): a server outside an availability group has no replica state, and its lag is 0. The primary
///     names a database that does not exist, so an answer came from the read connection.
/// </summary>
[Trait("Category", "Testcontainers")]
public sealed class ReplicaLagOnSqlServerTests(SqlServerContainerFixture fixture) : IClassFixture<SqlServerContainerFixture>
{
    [Fact]
    public async Task OnAReadConnectionOutsideAnAvailabilityGroup_TheLagIsZero()
    {
        var absent = new SqlConnectionStringBuilder(fixture.ConnectionString) { InitialCatalog = "absent_" + Guid.NewGuid().ToString("N") }.ConnectionString;

        var report = await ReplicaLagHealthContributorTests.Contributor(absent, fixture.ConnectionString,
            static (options, primary) => options.UseSqlServer(primary)).CheckAsync();

        report.Status.Should().Be(ContributorHealthStatus.Healthy, report.Message);
        report.Message.Should().Be("The read connection of 'AppDatabase' is 0 s behind");
    }
}
