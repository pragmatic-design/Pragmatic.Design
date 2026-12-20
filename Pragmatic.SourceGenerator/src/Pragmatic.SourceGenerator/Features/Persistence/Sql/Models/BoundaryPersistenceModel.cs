using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Models;

/// <summary>
///     A boundary's <c>Add{Boundary}Persistence</c>: its unit of work keyed by its type, its entities' repositories, on one engine; and its event
///     outbox when the boundary is <c>[EnableEventOutbox]</c> and Pragmatic.Events.Engines is referenced (<paramref name="EventOutbox" />); its
///     Messaging outbox when the boundary is <c>[EnableOutbox]</c> and Pragmatic.Messaging.Engines is referenced (<paramref name="MessagingOutbox" />);
///     the audit trail's entries when one of its entities is <c>[Audited]</c> and Pragmatic.Audit.Engines is referenced (<paramref name="AuditedEntities" />);
///     the notification store when the boundary is <c>[StoresNotifications]</c> and Pragmatic.Notifications.Engines is referenced
///     (<paramref name="NotificationStore" />); the application's <c>MultiTenancyOptions.RequireTenant</c> handed to the unit of work when
///     Pragmatic.MultiTenancy is referenced (<paramref name="MultiTenancy" />).
/// </summary>
internal sealed record BoundaryPersistenceModel(string Hint, string? Namespace, string BoundaryName, string BoundaryType, EngineRegistrationModel Engine, EquatableArray<string> EntityTypes,
    bool EventOutbox, bool MessagingOutbox, bool AuditedEntities, bool NotificationStore, bool MultiTenancy)
{
    /// <summary>
    ///     True when the boundary is <c>[EnableJobPersistence]</c> and Pragmatic.Jobs.Engines is referenced: its session is handed to the job store,
    ///     which the host chooses (<c>UseSqlPersistence()</c>, <c>UseDocumentsPersistence()</c>).
    /// </summary>
    public bool JobStore { get; init; }

    /// <summary>
    ///     The engine's registration of the users' profile data, fully qualified, when the boundary is <c>[EnableUserData]</c> and
    ///     Pragmatic.Persistence.UserData.Engines is referenced (#1144); null otherwise.
    /// </summary>
    public string? UserData { get; init; }

    /// <summary>
    ///     The engine's registration of the report queries, fully qualified, when the boundary is <c>[EnableReportQueries]</c> and
    ///     Pragmatic.Persistence.ReportQueries.Engines is referenced (#1145); null otherwise.
    /// </summary>
    public string? ReportQueries { get; init; }

    /// <summary>
    ///     The <c>[VisibleBy]</c> dimensions the boundary's entities declare, one each: the caller's ids of each are what the engine's statements read
    ///     (<c>DimensionIds</c>), so the boundary registers the caller's visibility and a source per dimension, as EF Core's query filters do.
    /// </summary>
    public EquatableArray<VisibleByModel> VisibilityDimensions { get; init; } = EquatableArray<VisibleByModel>.Empty;

    /// <summary>The boundary's <c>[PragmaticUser]</c> entities, each registered as its <c>IUserLookup&lt;TUser&gt;</c> (#593).</summary>
    public EquatableArray<string> UserLookups { get; init; } = EquatableArray<string>.Empty;

    /// <summary>The nested read repository that is the lookup (<c>SqlReadRepository</c>), built over the boundary's session.</summary>
    public string? UserLookupRepository { get; init; }

    /// <summary>
    ///     The assembly's <c>Add{Prefix}LookupCaches</c>, fully qualified, when the boundary has a <c>[Lookup]</c> entity (#881); null otherwise. An
    ///     engine's module carries no persistence metadata for a host to read the registration from, so its boundary's registration calls it.
    /// </summary>
    public string? LookupRegistration { get; init; }

    /// <summary>
    ///     The phase that judges the custom field values a save writes, fully qualified, when the boundary has a <c>[HasCustomFields]</c> entity and
    ///     the engine judges them (#1135); null otherwise.
    /// </summary>
    public string? CustomFieldPhase { get; init; }

    /// <summary>
    ///     The phase that recomputes the display name of each row a save writes, fully qualified, when the boundary has a <c>[HasDisplayName]</c>
    ///     entity and the engine composes names (#1136); null otherwise.
    /// </summary>
    public string? DisplayNamePhase { get; init; }

    /// <summary>The display name database over the boundary's session, fully qualified; null with <see cref="DisplayNamePhase" />.</summary>
    public string? DisplayNameDatabase { get; init; }
}
