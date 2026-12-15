using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Pragmatic.Migrations;
using Pragmatic.Migrations.Configuration;
using Pragmatic.Migrations.Runner;
using Pragmatic.Persistence.Documents.Core.Tests;
using Pragmatic.Persistence.Documents.Mongo;
using Testcontainers.PostgreSql;
using Xunit;

namespace PragmaticNaming.Tests;

/// <summary>
///     The host's two databases: PostgreSQL, with the schema the generator described for this host (<c>DefaultSchema</c>, snake_case) applied
///     by Pragmatic.Migrations' runner, no table written by hand; and a standalone MongoDB. A server that does not start fails the tests: the
///     gate refuses to run this suite without Docker, so no failure here is Docker's absence.
/// </summary>
public sealed class NamingConventionDatabases : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;
    private IContainer? _mongo;

    public string PostgreSql => _postgres!.GetConnectionString();

    public MongoClient Mongo { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _postgres = new PostgreSqlBuilder("postgres:16-alpine").Build();
        _mongo = new ContainerBuilder("mongo:9").WithPortBinding(27017, true)
            .WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new LoggedUnlessExited("Waiting for connections"), static wait => wait.WithTimeout(TimeSpan.FromMinutes(2)))).Build();
        await _postgres.StartAsync();
        await _mongo.StartAsync();
        Mongo = new MongoClient($"mongodb://{_mongo.Hostname}:{_mongo.GetMappedPublicPort(27017)}/");

        var services = new ServiceCollection();
        new MigrationsBuilder(services).UseProvider(MigrationConstants.ProviderPostgreSql, cs => new NpgsqlConnection(cs)).Build();
        await using var provider = services.BuildServiceProvider();
        var migrated = await provider.GetRequiredService<IMigrationRunner>()
            .MigrateAsync(new MigrationContext(PostgreSql, DefaultSchema.Current, provider.GetRequiredService<MigrationOptions>()));
        if (!migrated.Success)
            throw new InvalidOperationException($"The generated schema did not migrate: {migrated.Error}\n{migrated.GeneratedSql}");
    }

    public async Task DisposeAsync()
    {
        if (Mongo is not null)
            await Mongo.DisposeAsync();
        foreach (var container in new IContainer?[] { _postgres, _mongo })
        {
            if (container is not null)
                await container.DisposeAsync();
        }
    }
}
