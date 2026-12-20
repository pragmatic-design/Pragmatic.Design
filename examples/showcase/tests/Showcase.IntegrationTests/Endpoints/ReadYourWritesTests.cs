using System.Net;
using Pragmatic.Testing.Assertions;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.Endpoints;

/// <summary>
///     The window after a write (#1146), at its default: a caller who has just written reads the primary, so the page they reload shows what they
///     saved, while another caller of the same tenant, who wrote nothing, still reads the replica.
/// </summary>
public class ReadYourWritesTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    protected override bool NeedsItsOwnHost => true;

    protected override IReadOnlyDictionary<string, string?>? OwnHostSettings => new Dictionary<string, string?>
    {
        ["ConnectionStrings:App:Read"] = Fixture.ReplicaConnectionString,
    };

    [Fact]
    public async Task TheWriter_ReadsTheirOwnWrite_AndSomeoneElseReadsTheReplica()
    {
        var tenant = $"ryw-{Guid.NewGuid():N}";
        var writer = CreateClientAs($"writer-{Guid.NewGuid():N}", tenantId: tenant);
        var reader = CreateClientAs($"reader-{Guid.NewGuid():N}", tenantId: tenant);

        var id = await ReadsOnTheReplicaTests.AddPropertyAsync(writer, "Just written");

        var own = await writer.GetAsync($"/api/properties/{id}");
        own.StatusCode.Should().Be(HttpStatusCode.OK, "the writer is inside the window, so the read went to the primary");

        var other = await reader.GetAsync($"/api/properties/{id}");
        other.StatusCode.Should().Be(HttpStatusCode.NotFound, "the window is the writer's: anyone else reads the replica, which has no copy");
    }
}
