using System.Collections.Immutable;
using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Models;

/// <summary>
///     The stores the persistence generator writes into a host: which <c>Add{Boundary}DbContext</c>
///     registrations exist, and which databases get a <c>{Db}Schema</c> and a
///     <c>{Db}MigrationDbContext</c>.
/// </summary>
/// <remarks>
///     <para>
///         Composition writes the calls to all three and cannot see this generator's output, so the facts
///         travel through the pipeline. Assuming them from the <c>[Include&lt;TModule, TDatabase&gt;]</c>
///         alone would be wrong for a module with no entities yet, which is the first state of every
///         application: the host would name types nobody wrote.
///     </para>
///     <para>
///         Each set is the condition its emitter applies, restated: <c>GenerateDbContextRegistration</c>
///         writes one registration per boundary with a valid entity; <c>GenerateMigrationDbContexts</c>
///         and <c>GenerateSchemaMetadata</c> write one per database a valid entity's boundary is
///         assigned to. A change to either condition has to change <see cref="From" /> with it.
///     </para>
/// </remarks>
internal sealed record PersistedStoresModel
{
    /// <summary>A host with no persistence generator behind it: nothing to call.</summary>
    public static PersistedStoresModel None { get; } = new();

    /// <summary>Names of the generated registrations, e.g. <c>AddLeaveDbContext</c>.</summary>
    public EquatableArray<string> DbContextRegistrations { get; init; } = EquatableArray<string>.Empty;

    /// <summary>
    ///     The class the registrations are declared in, fully qualified —
    ///     <c>global::TimeOff.DbContextRegistrationExtensions</c>. The host calls them through it: its own
    ///     generated code lives in a namespace named after its assembly, which reaches this class only
    ///     when the assembly happens to be named under the modules' root.
    /// </summary>
    public string RegistrationClass { get; init; } = "";

    /// <summary>
    ///     Database types with at least one entity behind them, fully qualified without
    ///     <c>global::</c>.
    /// </summary>
    public EquatableArray<string> Databases { get; init; } = EquatableArray<string>.Empty;

    /// <summary>
    ///     Databases holding an <c>[Audited]</c> entity: the boundary context maps the audit trail's tables
    ///     there (<c>BoundaryDbContextModel.HasAuditedEntities</c>), so its migration creates them.
    /// </summary>
    public EquatableArray<string> AuditedDatabases { get; init; } = EquatableArray<string>.Empty;

    /// <summary>
    ///     Databases holding a <c>[DataSubject]</c>: with <c>Pragmatic.Privacy.EFCore</c> referenced the
    ///     boundary context maps the subject registry's tables there (<c>HasPrivacyRegistry</c>).
    /// </summary>
    public EquatableArray<string> SubjectDatabases { get; init; } = EquatableArray<string>.Empty;

    /// <summary>
    ///     The boundaries the Sql and documents engines persist with an <c>[Audited]</c> entity, when the host references
    ///     <c>Pragmatic.Audit.Engines</c>. Each counts as a place of its own beside <see cref="AuditedDatabases" />: the session is the
    ///     application's to open, so the host cannot tell that two boundaries open the same database.
    /// </summary>
    public EquatableArray<EngineBoundaryModel> AuditedEngineBoundaries { get; init; } = EquatableArray<EngineBoundaryModel>.Empty;

    /// <summary>
    ///     The boundaries the Sql and documents engines persist with a <c>[DataSubject]</c>, when the host references
    ///     <c>Pragmatic.Privacy.Engines</c>: places of the subject registry beside <see cref="SubjectDatabases" />, counted as the trail's are.
    /// </summary>
    public EquatableArray<EngineBoundaryModel> SubjectEngineBoundaries { get; init; } = EquatableArray<EngineBoundaryModel>.Empty;

    /// <summary>
    ///     The places that hold the <c>[DataSubject]</c> entities: the EF Core databases (when <c>Pragmatic.Privacy.EFCore</c> is referenced)
    ///     and the engines' boundaries. The host registers the registry itself only when there is one.
    /// </summary>
    public int SubjectRegistryPlaces(bool privacyEFCore)
        => (privacyEFCore ? SubjectDatabases.Count : 0) + SubjectEngineBoundaries.Count;

    /// <summary>
    ///     The places the trail's entries are written to: the EF Core databases with an <c>[Audited]</c> entity (when
    ///     <c>Pragmatic.Audit.EFCore</c> is referenced) and the engines' boundaries with one. The host registers the trail itself only when
    ///     there is one; with more, the application names the one the trail is read from.
    /// </summary>
    public int AuditTrailPlaces(bool auditEFCore)
        => (auditEFCore ? AuditedDatabases.Count : 0) + AuditedEngineBoundaries.Count;

    /// <summary>
    ///     The engines' boundaries with an <c>[Audited]</c> entity among <paramref name="entities" />, those of the referenced modules included,
    ///     ordered by name. Empty outside a host, or without <c>Pragmatic.Audit.Engines</c>.
    /// </summary>
    public static EquatableArray<EngineBoundaryModel> EngineAuditedBoundaries(
        ImmutableArray<EntityMetadataModel> entities, Core.DetectedFeatures features)
        => features.HasAuditEngines ? EngineBoundariesHolding(entities, features, static e => e.IsAudited) : EquatableArray<EngineBoundaryModel>.Empty;

    /// <summary>
    ///     The engines' boundaries with a <c>[DataSubject]</c> among <paramref name="entities" />, those of the referenced modules included,
    ///     ordered by name. Empty outside a host, or without <c>Pragmatic.Privacy.Engines</c>.
    /// </summary>
    public static EquatableArray<EngineBoundaryModel> EngineSubjectBoundaries(
        ImmutableArray<EntityMetadataModel> entities, Core.DetectedFeatures features)
        => features.HasPrivacyEngines ? EngineBoundariesHolding(entities, features, static e => e.IsDataSubject) : EquatableArray<EngineBoundaryModel>.Empty;

    /// <summary>
    ///     Every boundary the Sql and documents engines persist, those of the referenced modules included, ordered by name: each has
    ///     its session registered keyed by its type, which is what the host's database health check opens.
    /// </summary>
    public EquatableArray<EngineBoundaryModel> EngineBoundaries { get; init; } = EquatableArray<EngineBoundaryModel>.Empty;

    /// <summary>The engines' boundaries among <paramref name="entities" />, for <see cref="EngineBoundaries" />. Empty outside a host.</summary>
    public static EquatableArray<EngineBoundaryModel> EnginePersistedBoundaries(
        ImmutableArray<EntityMetadataModel> entities, Core.DetectedFeatures features)
        => EngineBoundariesHolding(entities, features, static _ => true);

    /// <summary>The engine that persists <paramref name="boundaryType" /> (fully qualified, with or without <c>global::</c>), or null.</summary>
    public string? EngineOf(string? boundaryType)
    {
        if (boundaryType is null)
            return null;
        var name = "global::" + StripGlobal(boundaryType);
        return EngineBoundaries.AsImmutableArray().FirstOrDefault(b => b.BoundaryType == name)?.Engine;
    }

    private static EquatableArray<EngineBoundaryModel> EngineBoundariesHolding(
        ImmutableArray<EntityMetadataModel> entities, Core.DetectedFeatures features, Func<EntityMetadataModel, bool> holds)
    {
        if (!features.IsHostMode || entities.IsDefaultOrEmpty)
            return EquatableArray<EngineBoundaryModel>.Empty;

        return entities
            .Where(e => e.IsValid && holds(e) && !string.IsNullOrEmpty(e.BoundaryTypeFullName)
                        && Core.PersistenceEngineMarker.HasEngine(e, features))
            .Select(e => (Boundary: "global::" + StripGlobal(e.BoundaryTypeFullName!), Engine: Core.PersistenceEngineMarker.EngineOf(e, features)!))
            .Where(p => p.Engine is Core.PersistenceEngineMarker.Sql or Core.PersistenceEngineMarker.Documents)
            .Distinct()
            .OrderBy(p => p.Boundary, StringComparer.Ordinal)
            .Select(p => new EngineBoundaryModel(p.Boundary, p.Engine))
            .ToImmutableArray();
    }

    public bool HasDbContextRegistration(string? methodName)
        => methodName is not null && DbContextRegistrations.AsImmutableArray().Contains(methodName);

    public bool HasDatabase(string? databaseTypeName)
        => databaseTypeName is not null
           && Databases.AsImmutableArray().Contains(StripGlobal(databaseTypeName));

    /// <summary>
    ///     Databases with a <c>{Db}Schema</c>, by class name, with the namespace it was written in: the ones the host migrates with
    ///     Pragmatic.Migrations. A superset of <see cref="Databases" /> wherever another engine than EF Core persists a boundary, since its
    ///     database has a schema and no EF Core migration context.
    /// </summary>
    public EquatableArray<SchemaDatabaseModel> SchemaDatabases { get; init; } = EquatableArray<SchemaDatabaseModel>.Empty;

    /// <summary>
    ///     The namespace the EF Core migration contexts (<c>{Db}MigrationDbContext</c>) are declared in: the host names them by it, with or
    ///     without a schema beside them (none without Pragmatic.Migrations).
    /// </summary>
    public string MigrationContextNamespace { get; init; } = "";

    /// <summary>The EF Core migration context of <paramref name="databaseSimpleName" />, fully qualified.</summary>
    public string MigrationDbContextOf(string databaseSimpleName)
        => string.IsNullOrEmpty(MigrationContextNamespace)
            ? $"global::{databaseSimpleName}MigrationDbContext"
            : $"global::{MigrationContextNamespace}.{databaseSimpleName}MigrationDbContext";

    /// <summary>The schema written for <paramref name="databaseTypeName" />, or null when none was.</summary>
    public SchemaDatabaseModel? SchemaOf(string? databaseTypeName)
    {
        if (databaseTypeName is null)
            return null;
        var name = StripGlobal(databaseTypeName);
        var simple = name.Substring(name.LastIndexOf('.') + 1);
        return SchemaDatabases.AsImmutableArray().FirstOrDefault(s => s.DatabaseName == simple);
    }

    public static PersistedStoresModel From(
        ImmutableArray<EntityMetadataModel> entities,
        DatabaseTopologyInfo topology,
        string registrationClass)
    {
        var valid = entities.IsDefaultOrEmpty
            ? ImmutableArray<EntityMetadataModel>.Empty
            : entities.Where(e => e.IsValid).ToImmutableArray();

        var registrations = valid
            .Where(e => !string.IsNullOrEmpty(e.BoundaryName))
            .Select(e => $"Add{e.BoundaryName}DbContext")
            .Distinct(StringComparer.Ordinal)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToImmutableArray();

        var databaseOfBoundary = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var assignment in topology.BoundaryToDatabase)
            databaseOfBoundary[StripGlobal(assignment.Key)] = StripGlobal(assignment.Value.DatabaseTypeName);

        ImmutableArray<string> DatabasesOf(IEnumerable<EntityMetadataModel> holders)
            => holders
                .Select(e => databaseOfBoundary.TryGetValue(StripGlobal(e.BoundaryTypeFullName ?? ""), out var db)
                    ? db
                    : null)
                .Where(db => db is not null)
                .Select(db => db!)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(db => db, StringComparer.Ordinal)
                .ToImmutableArray();

        return new PersistedStoresModel
        {
            DbContextRegistrations = registrations,
            RegistrationClass = registrationClass,
            Databases = DatabasesOf(valid),
            AuditedDatabases = DatabasesOf(valid.Where(e => e.IsAudited)),
            SubjectDatabases = DatabasesOf(valid.Where(e => e.IsDataSubject))
        };
    }

    public bool IsAuditedDatabase(string? databaseTypeName)
        => databaseTypeName is not null
           && AuditedDatabases.AsImmutableArray().Contains(StripGlobal(databaseTypeName));

    public bool IsSubjectDatabase(string? databaseTypeName)
        => databaseTypeName is not null
           && SubjectDatabases.AsImmutableArray().Contains(StripGlobal(databaseTypeName));

    private static string StripGlobal(string name)
        => name.StartsWith("global::", StringComparison.Ordinal) ? name.Substring(8) : name;
}
