using Conformance.Tests.Infrastructure;
using Npgsql;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Conformance.Tests.Cases;

/// <summary>
///     An <c>[OptionSet]</c> travels and is stored as its key: the member's number is nowhere, so reordering or renumbering the enum leaves
///     every stored row and every client readable.
/// </summary>
/// <remarks>
///     ⚠️ A round trip through the API cannot show this: a number written and read back is the same member too. What shows it is the
///     column itself, read without the application, and a body the set does not declare.
/// </remarks>
public class TheOptionSetKey(PostgresFixture fixture) : E2ETestBase(fixture)
{
    [Fact]
    public async Task TheColumnHoldsTheKey_NotTheNumber()
    {
        var id = (await ReadAsync(await PostAsync("/api/dispatches", new { reference = "DSP-KEY", state = "on-the-road" })))
            .GetProperty("id").GetGuid();

        var stored = await StoredStateAsync(id);

        stored.Should().Be("on-the-road", "the key [Option(\"on-the-road\")] declares, where the enum's number would be 1");
    }

    [Fact]
    public async Task AKeyTheSetDoesNotDeclare_IsRefused()
    {
        var response = await PostAsync("/api/dispatches", new { reference = "DSP-UNKNOWN", state = "lost" });

        ((int)response.StatusCode).Should().BeInRange(400, 499, "a key no member declares is the caller's mistake, not a default");
    }

    /// <summary>The control: the member's number, which a client of an integer enum would send, is not a key either.</summary>
    [Fact]
    public async Task TheMembersNumber_IsRefusedToo()
    {
        var response = await PostAsync("/api/dispatches", new { reference = "DSP-NUMBER", state = 1 });

        ((int)response.StatusCode).Should().BeInRange(400, 499, "the number is what the key replaces on the wire");
    }

    private async Task<string?> StoredStateAsync(Guid id)
    {
        var connection = new NpgsqlConnection(Fixture.ConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync().ConfigureAwait(false);
            var command = connection.CreateCommand();
            await using (command.ConfigureAwait(false))
            {
                command.CommandText = "SELECT \"State\" FROM \"Dispatches\" WHERE \"PersistenceId\" = @id";
                command.Parameters.AddWithValue("id", id);
                return (string?)await command.ExecuteScalarAsync().ConfigureAwait(false);
            }
        }
    }
}
