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
    }

    /// <summary>The call that asks <paramref name="database" /> to answer, and what it goes through, or null when nothing can.</summary>
    private (string Call, string Through)? ProbeOf(
        IGrouping<string, Models.HostIncludeModel> database,
        Dictionary<string, Models.DiscoveredModuleInfo> moduleByName)
    {
        var stores = _model.PersistedStores;
        foreach (var include in database)
        {
            if (include.HasExplicitDbContext && include.DbContextTypeName is { } context)
                return ($"{Services}.GetRequiredService<{context}>(scope).Database.CanConnectAsync(ct)", $"{GetSimpleName(context)}");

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
                        $"the {boundary.Name} boundary's {GetSimpleName(session)}");

                if (stores.HasDbContextRegistration(boundary.DbContextRegistrationMethod))
                    return ($"{KeyedServices}.GetRequiredKeyedService<global::Microsoft.EntityFrameworkCore.DbContext>(scope, typeof({boundaryType})).Database.CanConnectAsync(ct)",
                        $"the {boundary.Name} boundary's DbContext");
            }
        }

        return null;
    }
}
