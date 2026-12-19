extern alias generator;

using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Pragmatic.Migrations.Schema;
using Pragmatic.Persistence.Sql;

namespace PragmaticEntities.Tests;

/// <summary>
///     The schema of the suite's entities on each dialect, as the generator writes it for a host on that dialect's driver: a host's
///     <c>DefaultSchema</c> is typed for the one driver it references, and this suite migrates five databases. The generator runs in process
///     over the entities' source (<c>Entities.cs</c>, embedded) with the driver stood for by a type of the name it probes; the schema file is
///     compiled alone and read.
/// </summary>
internal static class DialectSchemas
{
    private const string Host = "public static class SchemaHost { public static void Main() { } }";

    /// <summary>
    ///     The Sql engine's bridge, by the type the generator recognises it by, and the converter it stores an <c>[OptionSet]</c> through
    ///     (<see cref="Shipment" />): the generator refuses an entity whose converter the compilation lacks.
    /// </summary>
    private const string SqlBridge = "namespace Pragmatic.Persistence.Sql { public static class PragmaticSqlFilters { } "
                                     + "public sealed class SqlOptionSet<TEnum, TOptions> where TEnum : struct, System.Enum { } }";

    /// <summary>
    ///     A boundary with [EnableEventOutbox] on the Sql engine: the database's schema has the outbox's table (<c>__EventOutbox</c>,
    ///     Pragmatic.Events.Engines' row), which <see cref="EventOutboxTests" /> writes and drains on each database; and one with [EnableOutbox],
    ///     whose table (<c>__OutboxMessages</c>, Pragmatic.Messaging.Engines' row) <see cref="MessagingOutboxTests" /> writes and reads (one
    ///     boundary carrying both would be PRAG0833). Two boundaries, and neither claims an entity: one alone would own every entity of the suite,
    ///     and a boundary changes their tables (the traits' children).
    /// </summary>
    private const string OutboxBoundary = "namespace PragmaticEntities.Tests { [Pragmatic.Actions.Attributes.Boundary] [Pragmatic.Events.Attributes.EnableEventOutbox] public sealed partial class HotelBoundary; "
                                          + "[Pragmatic.Actions.Attributes.Boundary] [Pragmatic.Messaging.Attributes.EnableOutbox] public sealed partial class FrontDeskBoundary; }";

    /// <summary>
    ///     Pragmatic.Authorization.Management imported into a third boundary, which claims no entity either: the package's tables
    ///     (Pragmatic.Authorization.Management.Engines' rows) in that boundary's database, which <see cref="AuthorizationManagementTests" />
    ///     writes and reads on each database.
    /// </summary>
    private const string StaffImport = "namespace PragmaticEntities.Tests { [Pragmatic.Actions.Attributes.Boundary] public sealed partial class StaffBoundary; "
                                       + "[Pragmatic.Composition.Attributes.Module] [Pragmatic.Composition.Attributes.UsePackage<Pragmatic.Authorization.Management.AuthorizationManagementPackage, StaffBoundary>] public sealed class StaffModule; }";

    /// <summary>
    ///     A fourth boundary with [StoresNotifications], which claims no entity either: the notification records' table (<c>__Notifications</c>,
    ///     Pragmatic.Notifications.Engines' row), which <see cref="NotificationStoreTests" /> writes and reads on each database.
    /// </summary>
    private const string NotificationsBoundary = "namespace PragmaticEntities.Tests { [Pragmatic.Actions.Attributes.Boundary] [Pragmatic.Notifications.Attributes.StoresNotifications] public sealed partial class InboxBoundary; }";

    /// <summary>
    ///     The stays' boundary, as the saga fixture compiles it (<c>SagaFixture.Sql</c>): [EnableSagaPersistence], so the
    ///     database's schema has the saga tables (Pragmatic.Messaging.Engines' rows) that <see cref="SagaStoreTests" /> runs StaySaga on.
    /// </summary>
    private const string SagasBoundary = "namespace PragmaticSagas.Tests { [Pragmatic.Actions.Attributes.Boundary] [Pragmatic.Messaging.Attributes.EnableSagaPersistence] public sealed partial class StaysBoundary; }";

    /// <summary>
    ///     A boundary with [EnableJobPersistence], which claims no entity either: the job store's tables (<c>__Jobs</c>, <c>__RecurringJobs</c>,
    ///     Pragmatic.Jobs.Engines' rows), which <see cref="JobStoreTests" /> leases, claims and purges on each database.
    /// </summary>
    private const string JobsBoundary = "namespace PragmaticEntities.Tests { [Pragmatic.Actions.Attributes.Boundary] [Pragmatic.Jobs.Attributes.EnableJobPersistence] public sealed partial class RosterBoundary; }";

    private static readonly ConcurrentDictionary<SqlDialect, SchemaVersion> Schemas = new();

    /// <summary>The database's schema on <paramref name="dialect" />.</summary>
    public static SchemaVersion For(SqlDialect dialect) => Schemas.GetOrAdd(dialect, Generate);

    private static SchemaVersion Generate(SqlDialect dialect)
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Latest)
            .WithFeatures([new KeyValuePair<string, string>("InterceptorsNamespaces", "Pragmatic.Persistence.Sql.Generated")]);
        var compilation = CSharpCompilation.Create("SchemaHost", new[] { Entities(), Resource("OnSoftDeleteEntities.cs"), Resource("Shipment.cs"), Resource("Carrier.cs"), Resource("Parcel.cs"), Resource("Harbour.cs"), Resource("Mooring.cs"), Resource("WorkOrder.cs"), Resource("Region.cs"), Resource("Team.cs"), Resource("ReferencedModule.Supplier.cs"), Resource("ReferencedModule.Part.cs"), Resource("ReferencedModule.ListedOnly.cs"), Resource("ReferencedModule.SupplierStatuses.cs"), Host, SqlBridge, OutboxBoundary, StaffImport, NotificationsBoundary, SagasBoundary, JobsBoundary, DriverProbe(dialect) }.Select(s => CSharpSyntaxTree.ParseText(s, parseOptions)),
            References([typeof(global::Pragmatic.Persistence.Entity.EntityAttribute), typeof(global::Pragmatic.MultiTenancy.ITenantEntity),
                typeof(global::Pragmatic.Validation.Attributes.MaxLengthAttribute),
                typeof(global::Pragmatic.Events.IDomainEvent), typeof(SchemaVersion), typeof(SqlSession),
                typeof(global::Pragmatic.Actions.Attributes.BoundaryAttribute), typeof(global::Pragmatic.Events.Attributes.EnableEventOutboxAttribute),
                typeof(global::Pragmatic.Events.Engines.Sql.EventOutboxRow),
                typeof(global::Pragmatic.Messaging.Attributes.EnableOutboxAttribute), typeof(global::Pragmatic.Messaging.Engines.Sql.OutboxMessageRow),
                typeof(global::Pragmatic.Audit.Engines.Sql.AuditEntryRow), typeof(global::Pragmatic.Audit.AuditEntry),
                typeof(global::Pragmatic.Comments.HasCommentsAttribute), typeof(global::Pragmatic.Notes.HasNotesAttribute), typeof(global::Pragmatic.Tags.HasTagsAttribute),
                typeof(global::Pragmatic.Attachments.HasAttachmentsAttribute), typeof(global::Pragmatic.Privacy.DataSubjectAttribute),
                typeof(global::Pragmatic.Privacy.Engines.Sql.SubjectRow), typeof(global::Pragmatic.Identity.PragmaticUserAttribute),
                typeof(global::Pragmatic.Identity.IdentityRecord), typeof(global::Pragmatic.Identity.Local.LocalIdentity),
                typeof(global::Pragmatic.Cryptography.ProtectedValue), typeof(global::Pragmatic.Cryptography.Engines.Sql.SqlProtectedValue),
                typeof(global::Pragmatic.Internationalization.Types.LocalizedString), typeof(global::Pragmatic.Internationalization.Engines.Sql.SqlLocalizedString),
                typeof(global::Pragmatic.Composition.Attributes.ModuleAttribute), typeof(global::Pragmatic.Authorization.Management.AuthorizationManagementPackage),
                typeof(global::Pragmatic.Authorization.Management.Engines.Sql.DynamicRoleRow),
                typeof(global::Pragmatic.Notifications.Attributes.StoresNotificationsAttribute), typeof(global::Pragmatic.Notifications.Engines.Sql.NotificationRow),
                typeof(global::Pragmatic.Messaging.Attributes.EnableSagaPersistenceAttribute), typeof(global::Pragmatic.Messaging.Engines.Sql.SagaInstanceRow),
                typeof(global::Pragmatic.Jobs.Attributes.EnableJobPersistenceAttribute), typeof(global::Pragmatic.Jobs.Engines.Sql.JobRow)]),
            new CSharpCompilationOptions(OutputKind.ConsoleApplication, nullableContextOptions: NullableContextOptions.Enable));
        CSharpGeneratorDriver.Create(new generator::Pragmatic.SourceGenerator.PragmaticSourceGenerator()).WithUpdatedParseOptions(parseOptions)
            .RunGeneratorsAndUpdateCompilation(compilation, out var generated, out _);
        var source = generated.SyntaxTrees.SingleOrDefault(t => t.FilePath.EndsWith("_Infra.Persistence.SchemaMetadata.g.cs", StringComparison.Ordinal))?.ToString()
            ?? throw new InvalidOperationException($"The generator wrote no schema on {dialect}: " + string.Join(", ", generated.SyntaxTrees.Select(t => Path.GetFileName(t.FilePath))));

        var schema = CSharpCompilation.Create("Schema" + dialect, [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            References([typeof(SchemaVersion)]), new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using var image = new MemoryStream();
        var emitted = schema.Emit(image);
        if (!emitted.Success)
            throw new InvalidOperationException($"The schema on {dialect} does not compile alone: " + string.Join("; ", emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        var holder = Assembly.Load(image.ToArray()).GetTypes().Single(t => t.Name == "DefaultSchema");
        return (SchemaVersion)holder.GetField("Current", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
    }

    /// <summary>The driver type the generator probes for each dialect.</summary>
    private static string DriverProbe(SqlDialect dialect) => dialect switch
    {
        SqlDialect.PostgreSql => "namespace Npgsql { public sealed class NpgsqlConnection { } }",
        SqlDialect.SqlServer => "namespace Microsoft.Data.SqlClient { public sealed class SqlConnection { } }",
        SqlDialect.MySql => "namespace MySqlConnector { public sealed class MySqlConnection { } }",
        SqlDialect.Oracle => "namespace Oracle.ManagedDataAccess.Client { public sealed class OracleConnection { } }",
        _ => "namespace Microsoft.Data.Sqlite { public sealed class SqliteConnection { } }",
    };

    private static string Entities() => "global using System; global using System.Collections.Generic;\n" + Resource("Entities.cs");

    /// <summary>
    ///     An embedded source: the suite's entities, or one of the other module's (<c>ReferencedModule.*</c>), whose tables are in the same
    ///     database. The suite reads those from their own assembly; their schema comes from their source here.
    /// </summary>
    private static string Resource(string name)
    {
        using var stream = typeof(DialectSchemas).Assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static List<MetadataReference> References(IEnumerable<Type> runtime)
        => ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p).StartsWith("System.", StringComparison.Ordinal) || Path.GetFileName(p) is "netstandard.dll" or "mscorlib.dll" or "Microsoft.Extensions.DependencyInjection.Abstractions.dll")
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .Concat(runtime.Select(t => t.Assembly.Location).Distinct().Select(l => MetadataReference.CreateFromFile(l)))
            .ToList();
}
