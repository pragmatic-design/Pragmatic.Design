// Pragmatic.SourceGenerator - Composition - The health of each database the host composes

using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Composition.Templates;

/// <summary>
///     Registers one <c>DatabaseHealthContributor</c> per database the host composes, so <c>/health</c> answers for the databases and
///     not only for the host's lifecycle.
/// </summary>
/// <remarks>
///     <para>
///         The host knows each database and what persists it at compile time, so the probe is written here rather than looked up at
///         run time: the first boundary of the database the host can open, through the unit its repositories use: the EF Core context
///         (<c>CanConnectAsync</c>), or the Sql or documents session the application registers for it (<c>PingAsync</c>). Opening the
///         same unit is what makes the check true: a connection string read on the side would answer for a database the repositories
///         might not reach.
///     </para>
///     <para>
///         A database whose boundaries have no store yet (no entity, every application's first state) has nothing to open, and gets no
///         contributor. A database per tenant is checked through the unit a request without a tenant opens: the catalog or default
///         connection, not each tenant's.
///     </para>
/// </remarks>
internal sealed partial class PragmaticHostTemplate
{
    private const string HealthContributor = "global::Pragmatic.Composition.ControlPlane.DatabaseHealthContributor";
    private const string ReplicaLagContributor = "global::Pragmatic.Persistence.Connections.ReplicaLagHealthContributor";
    private const string EfReplicaLag = "global::Pragmatic.Persistence.EFCore.Connections.EfReplicaLag";
    private const string KeyedServices = "global::Microsoft.Extensions.DependencyInjection.ServiceProviderKeyedServiceExtensions";
    private const string Services = "global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions";
    private const string SqlSessionType = "global::Pragmatic.Persistence.Sql.SqlSession";
    private const string DocSessionType = "global::Pragmatic.Persistence.Documents.DocSession";

    private void RenderDatabaseHealth(
        IGrouping<string, Models.HostIncludeModel> database,
        Dictionary<string, Models.DiscoveredModuleInfo> moduleByName,
        string databaseName)
    {
        if (ProbeOf(database, moduleByName) is not { } probe)
        {
            Comment($"Health — {databaseName} has no store to open yet: no contributor");
            return;
        }

        Comment($"Health — {databaseName}, through {probe.Through}");
        AppendLine($"services.AddSingleton<global::Pragmatic.ControlPlane.IHostHealthContributor>(static sp => new {HealthContributor}(");
        AppendLine($"    \"{databaseName}\", {Services}.GetRequiredService<global::Microsoft.Extensions.DependencyInjection.IServiceScopeFactory>(sp),");
        AppendLine($"    static (scope, ct) => {probe.Call}));");

        // Its read connection (#1146), on EF Core: the lag of the replica, through the same context opened on the read side.
        if (probe.Context is { } context && _model.DetectedFeatures.HasPersistenceEFCore
            && database.Any(static include => include.ReadConfigKey is { Length: > 0 }))
        {
            Comment($"Health — {databaseName}'s read connection: the replica's lag");
            AppendLine($"services.AddSingleton<global::Pragmatic.ControlPlane.IHostHealthContributor>(static sp => new {ReplicaLagContributor}(");
            AppendLine($"    \"{databaseName}\", {Services}.GetRequiredService<global::Microsoft.Extensions.DependencyInjection.IServiceScopeFactory>(sp),");
            AppendLine($"    static (scope, ct) => {EfReplicaLag}.ProbeAsync(scope, {context}, ct)));");
        }
    }

    /// <summary>
    ///     The call that asks <paramref name="database" /> to answer, what it goes through and, on EF Core, the expression of the context it
    ///     opens (from a <c>scope</c>); null when nothing can answer.
    /// </summary>
    private (string Call, string Through, string? Context)? ProbeOf(
        IGrouping<string, Models.HostIncludeModel> database,
        Dictionary<string, Models.DiscoveredModuleInfo> moduleByName)
    {
        var stores = _model.PersistedStores;
        foreach (var include in database)
        {
            if (include.HasExplicitDbContext && include.DbContextTypeName is { } context)
                return Ef($"{Services}.GetRequiredService<{context}>(scope)", GetSimpleName(context));

            foreach (var boundary in BoundariesOf(include, moduleByName, GetModuleSimpleName(include.ModuleTypeName)))
            {
                if (boundary.BoundaryTypeName is not { } type)
                    continue;
                var boundaryType = type.StartsWith("global::", StringComparison.Ordinal) ? type : "global::" + type;

                // The session its assembly's engine takes (a referenced module), else the engine this compilation's entities name (the
                // host's own boundaries, whose persistence class this run writes and cannot read back).
                var session = boundary.EngineSessionTypeName ?? stores.EngineOf(boundaryType) switch
                {
                    Core.PersistenceEngineMarker.Sql => SqlSessionType,
                    Core.PersistenceEngineMarker.Documents => DocSessionType,
                    _ => null,
                };
                if (session is not null)
                    return ($"{KeyedServices}.GetRequiredKeyedService<{session}>(scope, typeof({boundaryType})).PingAsync(ct)",
                        $"the {boundary.Name} boundary's {GetSimpleName(session)}", null);

                if (stores.HasDbContextRegistration(boundary.DbContextRegistrationMethod))
                    return Ef($"{KeyedServices}.GetRequiredKeyedService<global::Microsoft.EntityFrameworkCore.DbContext>(scope, typeof({boundaryType}))",
                        $"the {boundary.Name} boundary's DbContext");
            }
        }

        return null;

        static (string, string, string?) Ef(string context, string through) => ($"{context}.Database.CanConnectAsync(ct)", through, context);
    }
}
