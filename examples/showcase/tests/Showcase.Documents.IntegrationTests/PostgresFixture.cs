using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Pragmatic.Persistence.Documents;
using Pragmatic.Persistence.Documents.Core.Tests;
using Pragmatic.Persistence.Documents.Mongo;
using Showcase.Catalog.Entities;

namespace Showcase.IntegrationTests.Infrastructure;

/// <summary>
///     The suite's shared database fixture on the Showcase host on the documents engine: one standalone MongoDB server with the host's two
///     databases, showcase_app (Accounts, Booking, Catalog) and showcase_financial (Billing), as ShowcaseHostModule declares them.
/// </summary>
/// <remarks>
///     <para>
///         ⚠️ Named <c>PostgresFixture</c> although it starts MongoDB: every test of the suite receives the fixture under that name, and the
///         sources are linked, not copied. Its two connection strings name their database in the path, as the engine host reads them.
///     </para>
///     <para>
///         Nothing is migrated here: the host applies each boundary's documents schema (its collections and indexes) at start (#555). The
///         <c>[Lookup]</c> reference rows are seeded, as the EF Core suite's fixture seeds them, before any host boots (#881).
///     </para>
/// </remarks>
public sealed class PostgresFixture : IAsyncLifetime
{
    private IContainer? _mongo;

    /// <summary>The App database (Catalog + Booking + Accounts boundaries).</summary>
    public string AppConnectionString { get; private set; } = null!;

    /// <summary>The Financial database (Billing boundary).</summary>
    public string FinancialConnectionString { get; private set; } = null!;

    /// <summary>
    ///     A second App database on the same server, standing in for a replica (#1146): nothing copies the primary into it, so what a read
    ///     answers says which of the two it was sent to.
    /// </summary>
    public string ReplicaConnectionString { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _mongo = new ContainerBuilder("mongo:9").WithPortBinding(27017, true)
            .WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new LoggedUnlessExited("Waiting for connections"),
                static wait => wait.WithTimeout(TimeSpan.FromMinutes(2))))
            .Build();
        await _mongo.StartAsync().ConfigureAwait(false);

        var server = $"mongodb://{_mongo.Hostname}:{_mongo.GetMappedPublicPort(27017)}/";
        AppConnectionString = server + "showcase_app";
        FinancialConnectionString = server + "showcase_financial";
        ReplicaConnectionString = server + "showcase_app_replica";

        await SeedLookupCategoriesAsync().ConfigureAwait(false);
    }

    /// <summary>
    ///     Writes the <c>[Lookup]</c> rows the Catalog declares, once, into the App database: reference data, present when the application
    ///     starts and read once by the preload, as <c>SeededCategories</c> says. Through the engine's own session, so each document is the one
    ///     the host reads back.
    /// </summary>
    private async Task SeedLookupCategoriesAsync()
    {
        var client = new MongoClient(AppConnectionString);
        await using (client.ConfigureAwait(false))
        {
            var session = new DocSession(client, MongoSettings.Parse(AppConnectionString).Database!);
            await session.InsertManyAsync(
            [
                Category(SeededCategories.ResortId, SeededCategories.ResortName, 0, "/resort", parent: null),
                Category(SeededCategories.BeachResortId, SeededCategories.BeachResortName, 1, "/resort/beach-resort", SeededCategories.ResortId),
                Category(SeededCategories.RetiredResortId, SeededCategories.RetiredResortName, 1, "/resort/retired-resort", SeededCategories.ResortId, active: false),
            ]).ConfigureAwait(false);
        }
    }

    private static Category Category(Guid id, string name, int level, string path, Guid? parent, bool active = true)
    {
        var category = Showcase.Catalog.Entities.Category.Create();
        category.PersistenceId = id;
        category.SetName(name);
        category.SetDescription("Seeded lookup reference data");
        category.SetLevel(level);
        category.SetPath(path);
        category.SetParentId(parent);
        category.SetIsActive(active);
        return category;
    }

    /// <summary>The host every test shares, built once for the collection (as on the EF Core host).</summary>
    public ShowcaseWebFactory SharedHost => _sharedHost ??= new ShowcaseWebFactory(this);

    private ShowcaseWebFactory? _sharedHost;

    /// <summary>
    ///     Stops the server under a running host, as an outage would. Only for a fixture a test owns: the shared one serves every other
    ///     test.
    /// </summary>
    public Task StopDatabaseAsync() => _mongo!.StopAsync();

    public async Task DisposeAsync()
    {
        if (_sharedHost is not null)
            await _sharedHost.DisposeAsync().ConfigureAwait(false);
        if (_mongo is not null)
            await _mongo.DisposeAsync().ConfigureAwait(false);
    }
}
