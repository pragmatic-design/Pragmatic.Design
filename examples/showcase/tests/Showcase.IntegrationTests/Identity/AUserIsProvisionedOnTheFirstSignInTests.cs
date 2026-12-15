using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using Pragmatic.Identity;
using Pragmatic.Testing.Assertions;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.Identity;

/// <summary>
///     A subject an external identity provider signs in, and the Showcase has never seen, becomes exactly one
///     <c>AppUser</c> on its first request (#1171): <c>AppUser</c> implements <c>IProvisionedOnSignIn</c>.
/// </summary>
/// <remarks>
///     <para>
///         A host of its own, authenticated by OpenID Connect: the shared host trusts headers. The provider is
///         replaced by a key this class signs with, as Invoicing's tests do, so the real handler validates the
///         token and composes the key from its issuer and subject.
///     </para>
///     <para>
///         The race is held, not hoped for: a transaction of the test inserts the subject's row and keeps it open,
///         so both first requests find nothing, insert, and wait on the unique index. Only once both are waiting
///         is the transaction rolled back; one insert then wins and the other is refused, every run.
///     </para>
/// </remarks>
[Collection(IntegrationTestCollection.Name)]
[Trait("Category", "Integration")]
public sealed class AUserIsProvisionedOnTheFirstSignInTests(PostgresFixture fixture) : IAsyncLifetime
{
    private const string Authority = "https://idp.showcase.test";
    private const string Audience = "showcase-api";

    private static readonly SymmetricSecurityKey SigningKey = new(Encoding.UTF8.GetBytes("showcase-test-signing-key-32-chars!"));

    private ShowcaseWebFactory _factory = null!;

    public Task InitializeAsync()
    {
        _factory = new ShowcaseWebFactory(fixture,
            extraConfig: new Dictionary<string, string?>
            {
                ["Oidc:Authority"] = Authority,
                ["Oidc:Audience"] = Audience
            },
            extraServices: services => services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, jwt =>
            {
                var configuration = new OpenIdConnectConfiguration { Issuer = Authority };
                configuration.SigningKeys.Add(SigningKey);
                jwt.Configuration = configuration;
            }));
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync().ConfigureAwait(false);

    [Fact]
    public async Task AnUnknownSubject_IsAnsweredAndBecomesOneUser()
    {
        var subject = $"first-{Guid.NewGuid():N}";
        using var client = ClientFor(subject);

        var first = await client.GetAsync("api/accounts/me");
        first.StatusCode.Should().Be(HttpStatusCode.OK,
            "the subject's first request creates its user and reads it: {0}", await first.Content.ReadAsStringAsync());

        var second = await client.GetAsync("api/accounts/me");
        second.StatusCode.Should().Be(HttpStatusCode.OK, "the second request finds the user the first one created");

        (await UsersWithKeyAsync(KeyOf(subject))).Should().Be(1, "one subject is one user, however many requests it makes");
    }

    [Fact]
    public async Task TwoFirstRequestsThatMeet_BothSucceed_AndOneUserIsWritten()
    {
        var subject = $"race-{Guid.NewGuid():N}";
        var key = KeyOf(subject);

        var held = new NpgsqlConnection(fixture.AppConnectionString);
        await using (held.ConfigureAwait(false))
        {
            await held.OpenAsync();
            var transaction = await held.BeginTransactionAsync();
            await using (transaction.ConfigureAwait(false))
            {
                // The subject's row, uncommitted: invisible to both requests' reads, and in the way of both their inserts.
                var insert = new NpgsqlCommand(
                    """INSERT INTO "AppUsers" ("PersistenceId", "CreatedAt", "Identity_ExternalIdentityKey") VALUES (@id, now(), @key)""",
                    held, transaction);
                await using (insert.ConfigureAwait(false))
                {
                    insert.Parameters.AddWithValue("id", Guid.NewGuid());
                    insert.Parameters.AddWithValue("key", key);
                    await insert.ExecuteNonQueryAsync();
                }

                using var one = ClientFor(subject);
                using var other = ClientFor(subject);
                var requests = new[] { one.GetAsync("api/accounts/me"), other.GetAsync("api/accounts/me") };

                await WaitForBlockedInsertsAsync(2, TimeSpan.FromSeconds(30));
                await transaction.RollbackAsync();

                var responses = await Task.WhenAll(requests);
                foreach (var response in responses)
                    response.StatusCode.Should().Be(HttpStatusCode.OK,
                        "the request whose insert was refused reads the user the other one wrote: {0}", await response.Content.ReadAsStringAsync());
            }
        }

        (await UsersWithKeyAsync(key)).Should().Be(1, "the unique index lets one of the two inserts through");
    }

    private static string KeyOf(string subject) => ExternalIdentityKey.Compose(Authority, subject)!;

    private HttpClient ClientFor(string subject)
    {
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Authority,
            Audience = Audience,
            Claims = new Dictionary<string, object>
            {
                ["sub"] = subject,
                ["name"] = "Signed in elsewhere",
                ["permission"] = "accounts.app-user.read"
            },
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256)
        });

        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        client.DefaultRequestHeaders.Add("X-Tenant-Id", "test-tenant");
        return client;
    }

    /// <summary>Waits until <paramref name="count" /> sessions of the database wait on a lock: the two inserts, behind the held row.</summary>
    private async Task WaitForBlockedInsertsAsync(int count, TimeSpan timeout)
    {
        var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync();
            var deadline = DateTime.UtcNow + timeout;
            while (true)
            {
                var waiting = new NpgsqlCommand(
                    """SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND query LIKE '%INSERT INTO "AppUsers"%'""",
                    connection);
                await using (waiting.ConfigureAwait(false))
                {
                    if ((long)(await waiting.ExecuteScalarAsync())! >= count)
                        return;
                }

                DateTime.UtcNow.Should().BeBefore(deadline, $"{count} inserts wait behind the held row within {timeout}");
                await Task.Delay(50);
            }
        }
    }

    private async Task<long> UsersWithKeyAsync(string key)
    {
        var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync();
            var count = new NpgsqlCommand("""SELECT count(*) FROM "AppUsers" WHERE "Identity_ExternalIdentityKey" = @key""", connection);
            await using (count.ConfigureAwait(false))
            {
                count.Parameters.AddWithValue("key", key);
                return (long)(await count.ExecuteScalarAsync())!;
            }
        }
    }
}
