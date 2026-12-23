using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGenerator.Features.Persistence.Sql.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Sql.Templates;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

/// <summary>
///     The persistence of each boundary an engine serves, registered as Pragmatic registers a boundary's (<c>RepositoryRegistrationTemplate</c>,
///     <c>BoundaryKeyedServices</c>): the unit of work keyed by <c>typeof(TBoundary)</c>, its session with it, and each entity's
///     <c>IRepository&lt;T&gt;</c> and <c>IReadRepository&lt;T&gt;</c> unkeyed (an entity has one boundary). The session is the host's to open (its
///     connection, its database); the filters are built here from the services Pragmatic registers, and handed to it. One method per boundary,
///     <c>Add{Boundary}Persistence</c>: two boundaries on two engines in one host are two calls. Ported, this is the engine's branch of the template.
/// </summary>
/// <param name="engine">The engine's types and registrations.</param>
/// <param name="userLookup">
///     The nested read repository that is a <c>[PragmaticUser]</c>'s <c>IUserLookup&lt;TUser&gt;</c> on this engine, registered as it over the
///     boundary's session; null when the engine's read repository is not one yet.
/// </param>
/// <param name="customFieldPhase">
///     The save phase that judges custom field values, registered for a boundary with a <c>[HasCustomFields]</c> entity; null when the engine does
///     not judge them.
/// </param>
/// <param name="displayNamePhase">
///     The save phase that recomputes a row's display name, registered for a boundary with a <c>[HasDisplayName]</c> entity; null when the engine
///     does not compose names (the documents engine refuses the attribute).
/// </param>
/// <param name="displayNameDatabase">The display name database over the boundary's session, registered with <paramref name="displayNamePhase" />.</param>
/// <param name="userData">
///     The registration of an <c>[EnableUserData]</c> boundary's profile data over its session (Pragmatic.Persistence.UserData.Engines), called when
///     that package is referenced.
/// </param>
/// <param name="reportQueries">
///     The registration of an <c>[EnableReportQueries]</c> boundary's report queries over its session (Pragmatic.Persistence.ReportQueries.Engines),
///     called when that package is referenced.
/// </param>
internal sealed class PragmaticRegistration(EngineRegistrationModel engine, string? userLookup = null, string? customFieldPhase = null,
    string? displayNamePhase = null, string? displayNameDatabase = null, string? userData = null, string? reportQueries = null)
{
    public static readonly PragmaticRegistration Sql = new(new(
        "global::Pragmatic.Persistence.Sql.SqlSession", "global::Pragmatic.Persistence.Sql.Filters.ISqlFilters", "global::Pragmatic.Persistence.Sql.PragmaticSqlFilters",
        "global::Pragmatic.Persistence.Sql.SqlUnitOfWork", "global::Pragmatic.Persistence.Sql.ISqlSavePhase", "SqlRepository",
        "global::Pragmatic.Events.Engines.Sql.SqlEventOutboxExtensions.AddSqlEventOutbox",
        "global::Pragmatic.Messaging.Engines.Sql.SqlMessagingOutboxExtensions.AddSqlMessagingOutbox",
        "global::Pragmatic.Audit.Engines.Sql.SqlAuditExtensions.AddSqlAuditedEntities",
        "global::Pragmatic.Notifications.Engines.Sql.SqlNotificationStoreExtensions.AddSqlNotificationStore",
        "global::Pragmatic.Jobs.Engines.Sql.SqlJobStoreExtensions.AddSqlJobStore",
        "SqlPersistence", "Pragmatic.Persistence.Sql", "global::Pragmatic.Persistence.Sql.SqlCommitObservers.Attach"), userLookup: "SqlReadRepository",
        customFieldPhase: "global::Pragmatic.Persistence.Sql.SqlCustomFieldPhase",
        displayNamePhase: "global::Pragmatic.Persistence.Sql.SqlDisplayNamePhase",
        displayNameDatabase: "global::Pragmatic.Persistence.Sql.SqlDisplayNameDatabase",
        userData: "global::Pragmatic.Persistence.UserData.Engines.Sql.SqlUserDataExtensions.AddSqlUserData",
        reportQueries: "global::Pragmatic.Persistence.ReportQueries.Engines.Sql.SqlReportQueriesExtensions.AddSqlReportQueries");

    public static readonly PragmaticRegistration Documents = new(new(
        "global::Pragmatic.Persistence.Documents.DocSession", "global::Pragmatic.Persistence.Documents.Filters.IDocFilters", "global::Pragmatic.Persistence.Documents.PragmaticDocFilters",
        "global::Pragmatic.Persistence.Documents.DocUnitOfWork", "global::Pragmatic.Persistence.Documents.IDocSavePhase", "DocRepository",
        "global::Pragmatic.Events.Engines.Documents.DocEventOutboxExtensions.AddDocEventOutbox",
        "global::Pragmatic.Messaging.Engines.Documents.DocMessagingOutboxExtensions.AddDocMessagingOutbox",
        "global::Pragmatic.Audit.Engines.Documents.DocAuditExtensions.AddDocAuditedEntities",
        "global::Pragmatic.Notifications.Engines.Documents.DocNotificationStoreExtensions.AddDocNotificationStore",
        "global::Pragmatic.Jobs.Engines.Documents.DocJobStoreExtensions.AddDocJobStore",
        "DocPersistence", "Pragmatic.Persistence.Documents", "global::Pragmatic.Persistence.Documents.DocCommitObservers.Attach"), userLookup: "DocReadRepository",
        customFieldPhase: "global::Pragmatic.Persistence.Documents.DocCustomFieldPhase",
        userData: "global::Pragmatic.Persistence.UserData.Engines.Documents.DocUserDataExtensions.AddDocUserData",
        reportQueries: "global::Pragmatic.Persistence.ReportQueries.Engines.Documents.DocReportQueriesExtensions.AddDocReportQueries");

    /// <summary>The event outbox on the engines (Pragmatic.Events.Engines), by the type the generator recognises it by: its drainer's contract.</summary>
    internal const string EngineEventOutbox = "Pragmatic.Events.Engines.IEngineEventOutboxDrainer`1";

    /// <summary>The Messaging outbox on the engines (Pragmatic.Messaging.Engines), by the type the generator recognises it by: its Sql row.</summary>
    internal const string EngineMessagingOutbox = "Pragmatic.Messaging.Engines.Sql.OutboxMessageRow";

    /// <summary>The saga store on the engines (Pragmatic.Messaging.Engines), by the type the generator recognises it by: its Sql instance row.</summary>
    internal const string EngineSagaStore = "Pragmatic.Messaging.Engines.Sql.SagaInstanceRow";

    /// <summary>The saga store's step row on the Sql engine, beside the instances.</summary>
    internal const string EngineSagaStepRow = "Pragmatic.Messaging.Engines.Sql.SagaStepRow";

    /// <summary>True when <paramref name="boundary" /> carries <c>[EnableSagaPersistence]</c> (Pragmatic.Messaging's): its sagas are kept in its database.</summary>
    internal static bool EnablesSagaPersistence(INamedTypeSymbol boundary)
        => boundary.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == AttributeNames.EnableSagaPersistence);

    /// <summary>The notification store on the engines (Pragmatic.Notifications.Engines), by the type the generator recognises it by: its Sql row.</summary>
    internal const string EngineNotificationStore = "Pragmatic.Notifications.Engines.Sql.NotificationRow";

    /// <summary>The users' profile data on the engines (Pragmatic.Persistence.UserData.Engines), by the type the generator recognises it by: its Sql row.</summary>
    internal const string EngineUserData = "Pragmatic.Persistence.UserData.Engines.Sql.UserDataRow";

    /// <summary>The users' profile data's collection on the documents engine.</summary>
    internal const string EngineUserDataDocument = "Pragmatic.Persistence.UserData.Engines.Documents.UserDataDocument";

    /// <summary>True when <paramref name="boundary" /> carries <c>[EnableUserData]</c>: its database holds its users' profile data (#1144).</summary>
    internal static bool EnablesUserData(INamedTypeSymbol boundary)
        => boundary.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == AttributeNames.EnableUserData);

    /// <summary>The report queries on the engines (Pragmatic.Persistence.ReportQueries.Engines), by the type the generator recognises it by: its Sql row.</summary>
    internal const string EngineReportQueries = "Pragmatic.Persistence.ReportQueries.Engines.Sql.ReportQueryRow";

    /// <summary>The report queries' collection on the documents engine.</summary>
    internal const string EngineReportQueriesDocument = "Pragmatic.Persistence.ReportQueries.Engines.Documents.ReportQueryDocument";

    /// <summary>True when <paramref name="boundary" /> carries <c>[EnableReportQueries]</c>: its database holds its report queries (#1145).</summary>
    internal static bool EnablesReportQueries(INamedTypeSymbol boundary)
        => boundary.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == AttributeNames.EnableReportQueries);

    /// <summary>The job store on the engines (Pragmatic.Jobs.Engines), by the type the generator recognises it by: its Sql job row.</summary>
    internal const string EngineJobStore = "Pragmatic.Jobs.Engines.Sql.JobRow";

    /// <summary>The job store's recurring definitions on the Sql engine, beside the jobs.</summary>
    internal const string EngineRecurringJobRow = "Pragmatic.Jobs.Engines.Sql.RecurringJobRow";

    /// <summary>True when <paramref name="boundary" /> carries <c>[EnableJobPersistence]</c> (Pragmatic.Jobs'): its database holds the job store.</summary>
    internal static bool EnablesJobPersistence(INamedTypeSymbol boundary)
        => boundary.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == AttributeNames.EnableJobPersistence);

    /// <summary>The audit trail on the engines (Pragmatic.Audit.Engines), by the type the generator recognises it by: its Sql entry row.</summary>
    internal const string EngineAuditTrail = "Pragmatic.Audit.Engines.Sql.AuditEntryRow";

    /// <summary>
    ///     The application's multi-tenancy options (Pragmatic.MultiTenancy): where they exist, the unit of work is handed their
    ///     <c>RequireTenant</c>, as EF Core's generated registration hands it to the tenant interceptor.
    /// </summary>
    internal const string MultiTenancyOptions = "Pragmatic.MultiTenancy.MultiTenancyOptions";

    /// <summary>The subject registry on the engines (Pragmatic.Privacy.Engines), by the type the generator recognises it by: its Sql subject row.</summary>
    internal const string EngineSubjectRegistry = "Pragmatic.Privacy.Engines.Sql.SubjectRow";

    /// <summary>
    ///     The per-subject keys on the engines (Pragmatic.Cryptography.Engines), by the type the generator recognises them by: their Sql row. Kept
    ///     beside the subject registry, in the database of the <c>[DataSubject]</c> entities, as EF Core's schema keeps <c>__SubjectKeys</c>.
    /// </summary>
    internal const string EngineSubjectKeys = "Pragmatic.Cryptography.Engines.Sql.SubjectKeyRow";

    /// <summary>True when <paramref name="entity" /> carries <c>[DataSubject]</c>: its database holds the subject registry's tables, as EF Core's schema has them.</summary>
    internal static bool IsDataSubject(INamedTypeSymbol entity)
        => entity.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "Pragmatic.Privacy.DataSubjectAttribute");

    /// <summary>
    ///     One source per boundary of <paramref name="entities" /> (the ones the engine serves); none without the dependency injection abstractions
    ///     or the engine's unit of work in the compilation. An entity without a boundary is not registered: it has no key.
    /// </summary>
    public List<(string Hint, string Source)> For(Compilation compilation, IEnumerable<INamedTypeSymbol> entities)
    {
        var sources = new List<(string, string)>();
        if (compilation.GetTypeByMetadataName("Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions") is null
            || compilation.GetTypeByMetadataName(engine.UnitOfWork.Substring("global::".Length)) is null)
            return sources;
        var outbox = compilation.GetTypeByMetadataName(EngineEventOutbox) is not null;
        var messagingOutbox = compilation.GetTypeByMetadataName(EngineMessagingOutbox) is not null;
        var auditTrail = compilation.GetTypeByMetadataName(EngineAuditTrail) is not null;
        var notificationStore = compilation.GetTypeByMetadataName(EngineNotificationStore) is not null;
        var jobStore = compilation.GetTypeByMetadataName(EngineJobStore) is not null;
        var userDataStore = compilation.GetTypeByMetadataName(EngineUserData) is not null;
        var reportQueryStore = compilation.GetTypeByMetadataName(EngineReportQueries) is not null;
        var multiTenancy = compilation.GetTypeByMetadataName(MultiTenancyOptions) is not null;
        var lookupRegistration = LookupRegistrationOf(compilation, entities);
        // By name, not by symbol: a trait's child the engine persists comes from the compilation with the shape, its boundary with it
        // (SqlInterceptorGenerator.ShapeDeclaredEntities), and is registered with the boundary's other entities all the same.
        foreach (var group in entities.Select(e => (Entity: e, Boundary: PragmaticPermissions.BoundaryOf(e) as INamedTypeSymbol)).Where(p => p.Boundary is not null)
                     .GroupBy(p => p.Boundary!.ToDisplayString(), System.StringComparer.Ordinal).OrderBy(g => g.Key, System.StringComparer.Ordinal))
        {
            var boundary = group.First().Boundary!;
            if (boundary.ContainingAssembly?.Name != compilation.Assembly.Name)
                continue; // a boundary of a referenced assembly registers there
            var model = new BoundaryPersistenceModel(
                VirtualFolderHints.ForType(boundary.Name, engine.Artifact, boundary.ContainingNamespace.ToDisplayString()),
                boundary.ContainingNamespace.IsGlobalNamespace ? null : boundary.ContainingNamespace.ToDisplayString(),
                boundary.Name,
                boundary.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                engine,
                group.Select(p => p.Entity).OrderBy(e => e.ToDisplayString(), System.StringComparer.Ordinal).Select(e => e.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).ToEquatableArray(),
                outbox && EnablesEventOutbox(boundary),
                messagingOutbox && EnablesMessagingOutbox(boundary),
                auditTrail && group.Any(p => IsAudited(p.Entity)),
                notificationStore && StoresNotifications(boundary),
                multiTenancy)
            {
                JobStore = jobStore && EnablesJobPersistence(boundary),
                UserData = userDataStore && EnablesUserData(boundary) ? userData : null,
                ReportQueries = reportQueryStore && EnablesReportQueries(boundary) ? reportQueries : null,
                UserLookups = userLookup is null
                    ? EquatableArray<string>.Empty
                    : group.Select(p => p.Entity).Where(e => Identity.Transforms.UserEntityTransform.MatchPropertyOf(e) is not null)
                        .Select(e => e.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)).OrderBy(t => t, System.StringComparer.Ordinal).ToEquatableArray(),
                UserLookupRepository = userLookup,
                LookupRegistration = group.Any(p => IsLookup(p.Entity)) ? lookupRegistration : null,
                CustomFieldPhase = group.Any(p => HasCustomFields(p.Entity)) ? customFieldPhase : null,
                DisplayNamePhase = group.Any(p => Core.TraitPropertyResolver.HasDisplayName(p.Entity)) ? displayNamePhase : null,
                DisplayNameDatabase = group.Any(p => Core.TraitPropertyResolver.HasDisplayName(p.Entity)) ? displayNameDatabase : null,
                VisibilityDimensions = group.SelectMany(p => Persistence.Transforms.EntityTransform.GetVisibleBy(p.Entity)).GroupBy(d => d.Dimension, System.StringComparer.Ordinal)
                    .Select(d => d.First()).OrderBy(d => d.Dimension, System.StringComparer.Ordinal).ToEquatableArray(),
            };
            sources.Add((model.Hint, new BoundaryPersistenceTemplate(model).ToSourceText().ToString()));
        }

        return sources;
    }

    /// <summary>
    ///     The <c>[Audited]</c> entities of <paramref name="entities" /> whose boundary <see cref="For" /> registers here without the phase that writes
    ///     their trail: the engine is referenced and Pragmatic.Audit.Engines is not. The host registers the trail's reader on its own count of the
    ///     <c>[Audited]</c> entities, so without the phase every read answers an empty trail; empty when <see cref="For" /> registers nothing.
    /// </summary>
    public List<INamedTypeSymbol> AuditedWithoutTrail(Compilation compilation, IEnumerable<INamedTypeSymbol> entities)
    {
        if (compilation.GetTypeByMetadataName("Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions") is null
            || compilation.GetTypeByMetadataName(engine.UnitOfWork.Substring("global::".Length)) is null
            || compilation.GetTypeByMetadataName(EngineAuditTrail) is not null)
            return [];
        return entities.Where(e => IsAudited(e) && PragmaticPermissions.BoundaryOf(e) is INamedTypeSymbol boundary
                                   && boundary.ContainingAssembly?.Name == compilation.Assembly.Name)
            .OrderBy(e => e.ToDisplayString(), System.StringComparer.Ordinal).ToList();
    }

    /// <summary>True when <paramref name="entity" /> carries <c>[Lookup]</c> (Pragmatic.Persistence's): its rows are cached in memory.</summary>
    internal static bool IsLookup(INamedTypeSymbol entity)
        => entity.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "Pragmatic.Persistence.Entity.LookupAttribute");

    /// <summary>True when <paramref name="entity" /> declares <c>[HasCustomFields]</c>: its saves are judged against the tenant's definitions.</summary>
    private static bool HasCustomFields(INamedTypeSymbol entity)
        => entity.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == AttributeNames.HasCustomFields);

    /// <summary>
    ///     The <c>Add{Prefix}LookupCaches</c> the generator writes for this assembly's <c>[Lookup]</c> entities (<c>AdvancedFeature</c>), by the
    ///     same rule that names it there: the namespaces of the lookups. Null when the assembly declares none.
    /// </summary>
    /// <remarks>
    ///     ASSUMPTION: the lookups named here are the ones the engine serves in this assembly. <c>AdvancedFeature</c> names the method from every
    ///     lookup of the compilation that an engine persists, which is the same set unless one assembly splits its lookups across two engines.
    /// </remarks>
    private static string? LookupRegistrationOf(Compilation compilation, IEnumerable<INamedTypeSymbol> entities)
    {
        var lookups = entities.Where(e => SymbolEqualityComparer.Default.Equals(e.ContainingAssembly, compilation.Assembly) && IsLookup(e))
            .Select(e => new Persistence.Models.EntityMetadataModel
            {
                TypeName = e.Name,
                FullTypeName = e.ToDisplayString(),
                Namespace = e.ContainingNamespace.ToDisplayString(),
                IdType = "System.Guid", // not read: the method's name comes from the namespaces alone
                IsLookup = true,
                IsValid = true,
            })
            .ToImmutableArray();
        return Persistence.Templates.LookupCacheRegistrationTemplate.RegistrationMethodFor(lookups);
    }

    /// <summary>True when <paramref name="boundary" /> carries <c>[EnableEventOutbox]</c> (Pragmatic.Events'): its saves write their events to an outbox.</summary>
    internal static bool EnablesEventOutbox(INamedTypeSymbol boundary)
        => boundary.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "Pragmatic.Events.Attributes.EnableEventOutboxAttribute");

    /// <summary>True when <paramref name="boundary" /> carries <c>[StoresNotifications]</c> (Pragmatic.Notifications'): its database holds the notification records.</summary>
    internal static bool StoresNotifications(INamedTypeSymbol boundary)
        => boundary.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == AttributeNames.StoresNotifications);

    /// <summary>True when <paramref name="boundary" /> carries <c>[EnableOutbox]</c> (Pragmatic.Messaging's): its saves write their events to an outbox.</summary>
    internal static bool EnablesMessagingOutbox(INamedTypeSymbol boundary)
        => boundary.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "Pragmatic.Messaging.Attributes.EnableOutboxAttribute");

    /// <summary>
    ///     True when <paramref name="entity" /> carries <c>[Audited]</c>: its writes append to the audit trail. By the attribute, not by
    ///     <c>IAuditedEntity</c>, which another output of this generator adds and this one cannot see.
    /// </summary>
    internal static bool IsAudited(INamedTypeSymbol entity)
        => entity.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "Pragmatic.Persistence.Entity.AuditedAttribute");
}
