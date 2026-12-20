using Npgsql;
using Pragmatic.Composition;
using Pragmatic.ControlPlane;
using Pragmatic.Migrations.Extensions;
using Pragmatic.Notifications.Configuration;
using Pragmatic.Persistence.Connections;
using Pragmatic.Persistence.Sql;
using Showcase.Accounts;
using Showcase.Accounts.Sql.Generated;
using Showcase.Billing;
using Showcase.Booking;
using Showcase.Catalog;

namespace Showcase.Host;

/// <summary>The host's wiring on the Sql engine, over PostgreSQL: in place of src/Showcase.Host/Engine/ShowcaseEngine.EfCore.cs.</summary>
internal static partial class ShowcaseEngine
{
    private const string AppDatabase = "App";
    private const string FinancialDatabase = "Financial";

    // The App database's read connection (#1146), as ShowcaseAppDatabase declares it for EF Core: absent, its reads use the primary.
    private const string AppReadDatabase = "App:Read";

    /// <summary>
    ///     Each boundary's session, on the database ShowcaseHostModule puts it in: Accounts, Booking and Catalog in ConnectionStrings:App,
    ///     Billing in ConnectionStrings:Financial. One data source per database, which the container creates and disposes. The App database's
    ///     reads go to ConnectionStrings:App:Read when it is set.
    /// </summary>
    /// <remarks>
    ///     The connection strings are read when the data source is first resolved, not here: configuration a test host adds arrives after
    ///     this callback has run.
    /// </remarks>
    public static partial void UsePersistence(IPragmaticBuilder app)
    {
        app.Services.AddKeyedSingleton(AppDatabase, static (sp, _) => DataSource(sp, AppDatabase));
        app.Services.AddKeyedSingleton(FinancialDatabase, static (sp, _) => DataSource(sp, FinancialDatabase));
        app.Services.AddKeyedSingleton(AppReadDatabase, static (sp, _) => ReadDataSource(sp, AppReadDatabase));
        app.Services.AddReadYourWrites();

        app.Services.AddAccountsBoundaryPersistence(static (sp, filters) => Session(sp, AppDatabase, filters));
        app.Services.AddBookingBoundaryPersistence(static (sp, filters) => Session(sp, AppDatabase, filters));
        app.Services.AddCatalogBoundaryPersistence(static (sp, filters) => Session(sp, AppDatabase, filters));
        app.Services.AddBillingBoundaryPersistence(static (sp, filters) => Session(sp, FinancialDatabase, filters));

        // The App database's read connection in /health, through the Catalog boundary's session (the one the database's own check opens).
        app.Services.AddSingleton<IHostHealthContributor>(static sp => new ReplicaLagHealthContributor(
            nameof(ShowcaseAppDatabase), sp.GetRequiredService<IServiceScopeFactory>(),
            static (scope, ct) => SqlReplicaLag.ProbeAsync(scope.GetRequiredKeyedService<SqlSession>(typeof(CatalogBoundary)), ct)));
    }

    /// <summary>Pragmatic Migrations, over the schema the Sql engine's boundaries declare for each database.</summary>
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

    private static NpgsqlDataSource DataSource(IServiceProvider services, string database)
        => NpgsqlDataSource.Create(services.GetRequiredService<IConfiguration>().GetConnectionString(database)
            ?? throw new InvalidOperationException($"ConnectionStrings:{database} is required."));

    // A holder, not a data source: a keyed singleton cannot be null, and a host without the key reads its primary.
    private static ReadDataSource ReadDataSource(IServiceProvider services, string database)
        => new(services.GetRequiredService<IConfiguration>().GetConnectionString(database) is { Length: > 0 } read ? NpgsqlDataSource.Create(read) : null);

    private static SqlSession Session(IServiceProvider services, string database, Pragmatic.Persistence.Sql.Filters.ISqlFilters filters)
    {
        var connection = services.GetRequiredKeyedService<NpgsqlDataSource>(database).OpenConnection();
        var read = database == AppDatabase ? services.GetRequiredKeyedService<ReadDataSource>(AppReadDatabase).Source : null;
        return read is null
            ? new(connection, SqlDialect.PostgreSql) { Filters = filters }
            : new(connection, SqlDialect.PostgreSql)
            {
                Filters = filters,
                ReadConnection = read.OpenConnection,
                ReadsOnReadConnection = SqlReadRouting.ReadsOnReadConnection,
            };
    }
}
