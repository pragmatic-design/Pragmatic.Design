using Pragmatic.Composition;
using Pragmatic.ControlPlane;
using Pragmatic.Migrations.Extensions;
using Pragmatic.Notifications.Configuration;
using Pragmatic.Persistence.Connections;
using Pragmatic.Persistence.Documents;
using Pragmatic.Persistence.Documents.Mongo;
using Showcase.Accounts;
using Showcase.Accounts.Documents.Generated;
using Showcase.Billing;
using Showcase.Booking;
using Showcase.Catalog;

namespace Showcase.Host;

/// <summary>The host's wiring on the documents engine, over MongoDB: in place of src/Showcase.Host/Engine/ShowcaseEngine.EfCore.cs.</summary>
internal static partial class ShowcaseEngine
{
    private const string AppDatabase = "App";
    private const string FinancialDatabase = "Financial";

    // The App database's read connection (#1146), as ShowcaseAppDatabase declares it for EF Core: absent, its reads use the primary.
    private const string AppReadDatabase = "App:Read";

    /// <summary>
    ///     Each boundary's session, on the database ShowcaseHostModule puts it in: Accounts, Booking and Catalog in ConnectionStrings:App,
    ///     Billing in ConnectionStrings:Financial. Each connection string names its database in its path (<c>mongodb://host/showcase_app</c>);
    ///     one client per database, which the container creates and disposes. The App database's reads go to ConnectionStrings:App:Read when
    ///     it is set.
    /// </summary>
    /// <remarks>
    ///     The connection strings are read when the client is first resolved, not here: configuration a test host adds arrives after this
    ///     callback has run.
    /// </remarks>
    public static partial void UsePersistence(IPragmaticBuilder app)
    {
        app.Services.AddKeyedSingleton(AppDatabase, static (sp, _) => Client(sp, AppDatabase));
        app.Services.AddKeyedSingleton(FinancialDatabase, static (sp, _) => Client(sp, FinancialDatabase));
        app.Services.AddKeyedSingleton(AppReadDatabase, static (sp, _) => ReadClient(sp, AppReadDatabase));
        app.Services.AddReadYourWrites();

        app.Services.AddAccountsBoundaryPersistence(static (sp, filters) => Session(sp, AppDatabase, filters));
        app.Services.AddBookingBoundaryPersistence(static (sp, filters) => Session(sp, AppDatabase, filters));
        app.Services.AddCatalogBoundaryPersistence(static (sp, filters) => Session(sp, AppDatabase, filters));
        app.Services.AddBillingBoundaryPersistence(static (sp, filters) => Session(sp, FinancialDatabase, filters));

        // The App database's read client in /health, through the Catalog boundary's session (the one the database's own check opens).
        app.Services.AddSingleton<IHostHealthContributor>(static sp => new ReplicaLagHealthContributor(
            nameof(ShowcaseAppDatabase), sp.GetRequiredService<IServiceScopeFactory>(),
            static (scope, ct) => DocReplicaLag.ProbeAsync(scope.GetRequiredKeyedService<DocSession>(typeof(CatalogBoundary)), ct)));
    }

    /// <summary>
    ///     Pragmatic Migrations, with no SQL database to migrate: the generated start applies each boundary's documents schema (its
    ///     collections and indexes) with the migrations (#555).
    /// </summary>
    public static partial void UseSchema(IPragmaticBuilder app) => app.UsePragmaticMigrations();

    /// <summary>Nothing to add: the Booking boundary declares [StoresNotifications], and its generated registration puts the store on its session.</summary>
    public static partial void UseNotificationStore(NotificationsBuilder notifications, IPragmaticBuilder app)
    {
    }

    /// <summary>
    ///     The generated per-user culture provider, as on EF Core: it reads AppUser.PreferredCulture through the AppUserResolver, which reads
    ///     through the Accounts boundary's read repository on this engine.
    /// </summary>
    public static partial void UseUserCulture(IPragmaticBuilder app) => app.UseUserCulture();

    private static MongoClient Client(IServiceProvider services, string database)
        => new(MongoSettings.Parse(ConnectionString(services, database)));

    // A holder, not a client: a keyed singleton cannot be null, and a host without the key reads its primary.
    private static ReadClient ReadClient(IServiceProvider services, string database)
        => new(services.GetRequiredService<IConfiguration>().GetConnectionString(database) is { Length: > 0 } read ? MongoSettings.Parse(read) : null);

    private static DocSession Session(IServiceProvider services, string database, Pragmatic.Persistence.Documents.Filters.IDocFilters filters)
    {
        var client = services.GetRequiredKeyedService<MongoClient>(database);
        var name = MongoSettings.Parse(ConnectionString(services, database)).Database
                   ?? throw new InvalidOperationException($"ConnectionStrings:{database} names no database in its path.");
        var read = database == AppDatabase ? services.GetRequiredKeyedService<ReadClient>(AppReadDatabase) : null;
        return read?.Client is null
            ? new(client, name) { Filters = filters }
            : new(client, name)
            {
                Filters = filters,
                ReadClient = read.Client,
                ReadDatabase = read.Database,
                ReadsOnReadConnection = DocReadRouting.ReadsOnReadConnection,
            };
    }

    private static string ConnectionString(IServiceProvider services, string database)
        => services.GetRequiredService<IConfiguration>().GetConnectionString(database)
            ?? throw new InvalidOperationException($"ConnectionStrings:{database} is required.");
}
