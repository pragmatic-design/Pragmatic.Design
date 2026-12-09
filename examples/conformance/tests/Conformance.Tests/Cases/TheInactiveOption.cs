using System.Net;
using Conformance.Tests.Infrastructure;
using Npgsql;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Conformance.Tests.Cases;

/// <summary>
///     An option kept only for the rows that hold it: a write may no longer choose it.
/// </summary>
/// <remarks>
///     <para>
///         <c>DispatchState.Held</c> is declared <c>[Option(Active = false)]</c>. Choosing it is refused with a validation error on every
///         write path the generator emits: a create, an update, a patch (the update's state is optional) and a nested write.
///     </para>
///     <para>
///         ⚠️ <b>Choosing is not keeping.</b> A row that already holds <c>Held</c> stays writable: an update that sends it back unchanged,
///         or leaves it out, passes. A rule on the payload alone would refuse that too, and every edit form that round-trips the value would
///         break on the old rows; the check compares with what the row held before the write.
///     </para>
/// </remarks>
public class TheInactiveOption(PostgresFixture fixture) : E2ETestBase(fixture)
{
    private async Task<HttpResponseMessage> CreateAsync(string state, params object[] legs)
        => await PostAsync("/api/dispatches", new { reference = $"DSP-{Guid.NewGuid():N}"[..12], state, legs });

    [Fact]
    public async Task AnActiveOption_IsWrittenAsItsKey()
    {
        var created = await ReadAsync(await CreateAsync("on-the-road"));

        created.GetProperty("state").GetString().Should().Be("on-the-road", "an active option is a write like any other");
    }

    [Fact]
    public async Task AnInactiveOption_IsRefusedOnACreate()
    {
        var response = await CreateAsync("held");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task AnInactiveOption_IsRefusedOnAnUpdate_AndTheRowKeepsItsState()
    {
        var id = (await ReadAsync(await CreateAsync("planned"))).GetProperty("id").GetGuid();

        var refused = await PutAsync($"/api/dispatches/{id}", new { state = "held" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);

        var after = await ReadAsync(await PutAsync($"/api/dispatches/{id}", new { reference = "DSP-AFTER" }));
        after.GetProperty("state").GetString().Should().Be("planned", "a refused write leaves nothing behind");
    }

    [Fact]
    public async Task ARowThatHoldsTheOption_StaysWritable()
    {
        var id = (await ReadAsync(await CreateAsync("planned"))).GetProperty("id").GetGuid();
        await HoldAsync(id);

        var sentBack = await PutAsync($"/api/dispatches/{id}", new { reference = "DSP-KEPT", state = "held" });
        sentBack.EnsureSuccessStatusCode();
        var leftOut = await ReadAsync(await PutAsync($"/api/dispatches/{id}", new { reference = "DSP-KEPT-2" }));

        leftOut.GetProperty("state").GetString().Should().Be("held", "the row keeps the option it held");
    }

    [Fact]
    public async Task AnInactiveOption_IsRefusedInANestedWrite()
    {
        var id = (await ReadAsync(await CreateAsync("planned"))).GetProperty("id").GetGuid();

        var refused = await PutAsync($"/api/dispatches/{id}/legs", new object[] { new { id = Guid.NewGuid(), stop = "Milan", state = "held" } });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);

        var control = await PutAsync($"/api/dispatches/{id}/legs", new object[] { new { id = Guid.NewGuid(), stop = "Milan", state = "delivered" } });
        control.EnsureSuccessStatusCode();
    }

    /// <summary>Gives the row the inactive option the way an older version of the application would have: no write path can.</summary>
    private async Task HoldAsync(Guid id)
    {
        var connection = new NpgsqlConnection(Fixture.ConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync().ConfigureAwait(false);
            var command = connection.CreateCommand();
            await using (command.ConfigureAwait(false))
            {
                command.CommandText = "UPDATE \"Dispatches\" SET \"State\" = 'held' WHERE \"PersistenceId\" = @id";
                command.Parameters.AddWithValue("id", id);
                (await command.ExecuteNonQueryAsync().ConfigureAwait(false)).Should().Be(1, "the row is there to be held");
            }
        }
    }
}
