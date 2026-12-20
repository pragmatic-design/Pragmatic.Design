using Pragmatic.SourceGenerator.Features.Persistence.Sql.Models;
using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Templates;

/// <summary>
///     The persistence of a boundary an engine serves, registered as Pragmatic registers a boundary's: the unit of work keyed by
///     <c>typeof(TBoundary)</c>, its session with it, and each entity's <c>IRepository&lt;T&gt;</c> and <c>IReadRepository&lt;T&gt;</c> unkeyed (an
///     entity has one boundary). The session is the host's to open; the filters are built here from the services Pragmatic registers.
/// </summary>
internal sealed class BoundaryPersistenceTemplate(BoundaryPersistenceModel model) : CSharpTemplate
{
    private const string ServiceCollection = "global::Microsoft.Extensions.DependencyInjection.IServiceCollection";
    private const string Services = "global::Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions";
    private const string Keyed = "global::Microsoft.Extensions.DependencyInjection.ServiceProviderKeyedServiceExtensions";

    protected override string? GeneratorName => model.Engine.Generator;

    protected override string? SourceInfo => $"the persistence of {model.BoundaryName}";

    public override Artifact RenderOutput() => new(model.Hint, ToSourceText());

    public override void RenderFile()
    {
        var key = $"typeof({model.BoundaryType})";
        var e = model.Engine;
        var name = model.BoundaryName;
        if (model.Namespace is not null)
            AppendLine($"namespace {model.Namespace};");
        AppendLine();
        AppendLine($"/// <summary>The persistence of {name}: its unit of work keyed by its type, its entities' repositories.</summary>");
        AppendLine($"public static class {name}Persistence");
        AppendLine("{");
        AppendLine("    /// <summary>");
        AppendLine($"    ///     Registers {name}'s unit of work (keyed by <c>typeof({name})</c>) and its entities' repositories. <paramref name=\"session\" />");
        AppendLine("    ///     opens the boundary's session with the filters built from the request's services.");
        AppendLine("    /// </summary>");
        AppendLine($"    public static {ServiceCollection} Add{name}Persistence(this {ServiceCollection} services, global::System.Func<global::System.IServiceProvider, {e.Filters}, {e.Session}> session)");
        AppendLine("    {");
        // The toggle the filters below read, and the application's code switches filters off through (IgnoreFilter): on EF Core the boundary's
        // query filter registration adds it, and a host whose boundaries an engine persists has none of that.
        AppendLine("        global::Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddScoped<global::Pragmatic.Persistence.Query.Filters.IQueryFilterToggle, global::Pragmatic.Persistence.Query.Filters.QueryFilterToggle>(services);");
        // The request's ICommitObservers on the session it opens: every write through it is seen, the unit of work's and the ones that commit on
        // the session itself (an upload's own transaction, a job store's).
        AppendLine($"        {Services}.AddKeyedScoped<{e.Session}>(services, {key}, (sp, _) => {e.CommitObservers}(session(sp, new {e.BridgeFilters}(");
        AppendLine("            Get<global::Pragmatic.Identity.ICurrentUser>(sp), Get<global::Pragmatic.MultiTenancy.ITenantContext>(sp), Get<global::Pragmatic.Authorization.IUserScopeResolver>(sp),");
        AppendLine("            Get<global::Pragmatic.Persistence.Query.Filters.IQueryFilterToggle>(sp), Get<global::Pragmatic.Persistence.Query.Filters.QueryFilterOptions>(sp), Get<global::System.TimeProvider>(sp),");
        AppendLine("            All<global::Pragmatic.Persistence.Scopes.DataScopeRule>(sp), Get<global::Pragmatic.Persistence.Visibility.CallerVisibility>(sp))), All<global::Pragmatic.Persistence.Repository.ICommitObserver>(sp)));");
        // The application's RequireTenant, as EF Core's registration hands it to the tenant interceptor: without it a tenant's entity would be
        // written with no tenant resolved where the application requires one. Options nobody configured are the options' own defaults (the
        // secure one: required), read from the class rather than restated here. Without Pragmatic.MultiTenancy there is no option to read.
        var requireTenant = model.MultiTenancy
            ? "(Get<global::Microsoft.Extensions.Options.IOptions<global::Pragmatic.MultiTenancy.MultiTenancyOptions>>(sp)?.Value ?? new global::Pragmatic.MultiTenancy.MultiTenancyOptions()).RequireTenant"
            : "false";
        AppendLine($"        {Services}.AddKeyedScoped<{e.UnitOfWork}>(services, {key}, (sp, k) => new {e.UnitOfWork}(");
        AppendLine($"            {Keyed}.GetRequiredKeyedService<{e.Session}>(sp, k), Get<global::System.TimeProvider>(sp),");
        AppendLine($"            Get<global::Pragmatic.Identity.ICurrentUser>(sp), Get<global::Pragmatic.MultiTenancy.ITenantContext>(sp), {requireTenant}, All<global::Pragmatic.Persistence.Lifecycle.IGeneratedValueBinding>(sp),");
        AppendLine($"            Get<global::Pragmatic.Events.IDomainEventDispatcher>(sp), Phases<{e.Phase}>(sp, k), All<global::Pragmatic.Persistence.Scopes.DataScopeRule>(sp),");
        AppendLine("            new global::Pragmatic.Persistence.Lifecycle.EntitySavingHooksRunner(sp, All<global::Pragmatic.Persistence.Lifecycle.IEntitySavingHooks>(sp))));");
        AppendLine($"        {Services}.AddKeyedScoped<global::Pragmatic.Persistence.Repository.IUnitOfWork>(services, {key},");
        AppendLine($"            (sp, k) => {Keyed}.GetRequiredKeyedService<{e.UnitOfWork}>(sp, k));");
        foreach (var type in model.EntityTypes)
        {
            AppendLine($"        {Services}.AddScoped<global::Pragmatic.Persistence.Repository.IRepository<{type}>>(services,");
            AppendLine($"            sp => new {type}.{e.Repository}({Keyed}.GetRequiredKeyedService<{e.UnitOfWork}>(sp, {key})));");
            AppendLine($"        {Services}.AddScoped<global::Pragmatic.Persistence.Repository.IReadRepository<{type}>>(services,");
            AppendLine($"            sp => global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<global::Pragmatic.Persistence.Repository.IRepository<{type}>>(sp));");
            // The set-based writes and the upsert by the domain key, which an operation reaches through the interface (#1169): the same
            // repository over the boundary's unit of work.
            AppendLine($"        {Services}.AddScoped<global::Pragmatic.Persistence.Repository.IBulkRepository<{type}>>(services,");
            AppendLine($"            sp => new {type}.{e.Repository}({Keyed}.GetRequiredKeyedService<{e.UnitOfWork}>(sp, {key})));");
            // Its OnSaving hooks, run by the unit of work at the save (#644): one typed adapter per entity, so the save finds them by type.
            AppendLine("        global::Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions.TryAddEnumerable(services,");
            AppendLine($"            global::Microsoft.Extensions.DependencyInjection.ServiceDescriptor.Singleton<global::Pragmatic.Persistence.Lifecycle.IEntitySavingHooks, global::Pragmatic.Persistence.Lifecycle.EntitySavingHooks<{type}>>());");
        }

        // A [PragmaticUser]'s lookup, which its generated resolver reads through: the read repository over the boundary's session.
        foreach (var user in model.UserLookups)
        {
            AppendLine($"        {Services}.AddScoped<global::Pragmatic.Identity.IUserLookup<{user}>>(services,");
            AppendLine($"            sp => new {user}.{model.UserLookupRepository}({Keyed}.GetRequiredKeyedService<{e.Session}>(sp, {key})));");
        }

        if (model.EventOutbox)
        {
            AppendLine($"        // [EnableEventOutbox]: the save's events go to {name}'s outbox (its phase, keyed by the boundary), delivered by its drainer.");
            AppendLine($"        {e.EventOutbox}<{model.BoundaryType}>(services);");
        }

        if (model.MessagingOutbox)
        {
            AppendLine($"        // [EnableOutbox]: the save's events go to {name}'s Messaging outbox (its phase, keyed by the boundary), read by the delivery pump.");
            AppendLine($"        {e.MessagingOutbox}<{model.BoundaryType}>(services, \"{name}\");");
        }

        if (model.AuditedEntities)
        {
            AppendLine($"        // [Audited] entities: each write appends an entry to the audit trail, in the same save (the phase, keyed by {name}).");
            AppendLine($"        {e.AuditedEntities}<{model.BoundaryType}>(services);");
        }

        if (model.NotificationStore)
        {
            AppendLine($"        // [StoresNotifications]: the notification records in {name}'s database, through its session, in place of the in-memory store.");
            AppendLine($"        {e.NotificationStore}<{model.BoundaryType}>(services);");
        }

        if (model.JobStore)
        {
            AppendLine($"        // [EnableJobPersistence]: {name}'s session is the job store's, which the host chooses (jobs.Use*Persistence()).");
            AppendLine($"        {e.JobStore}<{model.BoundaryType}>(services);");
        }

        if (model.UserData is not null)
        {
            AppendLine($"        // [EnableUserData]: the users' profile data in {name}'s database, through its session.");
            AppendLine($"        {model.UserData}<{model.BoundaryType}>(services);");
        }

        if (model.ReportQueries is not null)
        {
            AppendLine($"        // [EnableReportQueries]: the report queries in {name}'s database, stored and run through its session.");
            AppendLine($"        {model.ReportQueries}<{model.BoundaryType}>(services);");
        }

        if (model.CustomFieldPhase is not null)
        {
            AppendLine($"        // [HasCustomFields]: the values a save writes are judged against the tenant's definitions (the phase, keyed by {name}).");
            AppendLine($"        {Services}.AddKeyedScoped<{e.Phase}>(services, {key},");
            AppendLine($"            static (sp, _) => new {model.CustomFieldPhase}(sp, Get<global::Pragmatic.Identity.ICurrentUser>(sp)));");
        }

        if (model is { DisplayNamePhase: { } displayNamePhase, DisplayNameDatabase: { } displayNameDatabase })
        {
            AppendLine($"        // [HasDisplayName]: the name of each row a save writes is composed in the database (the phase, keyed by {name}), and the");
            AppendLine("        // recompute and the triggers run their statements through the boundary's session.");
            AppendLine($"        {Services}.AddKeyedScoped<{e.Phase}>(services, {key}, static (sp, _) => new {displayNamePhase}(sp));");
            AppendLine($"        {Services}.AddKeyedScoped<global::Pragmatic.Persistence.DisplayNames.IDisplayNameDatabase>(services, {key},");
            AppendLine($"            static (sp, k) => new {displayNameDatabase}({Keyed}.GetRequiredKeyedService<{e.Session}>(sp, k)));");
        }

        if (model.LookupRegistration is not null)
        {
            AppendLine($"        // [Lookup]: the caches of the assembly's lookups, their preload and their reload after a commit (idempotent: each boundary calls it).");
            AppendLine($"        global::{model.LookupRegistration}(services);");
        }

        if (model.VisibilityDimensions.Length > 0)
        {
            // The caller's ids the statements' [VisibleBy] predicates read, by name: what EF Core's query filter registration adds, which a host
            // whose boundaries an engine persists does not call. Idempotent, as each boundary with a dimension calls it.
            const string Visibility = "global::Pragmatic.Persistence.Visibility";
            const string Extensions = "global::Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions";
            AppendLine($"        // [VisibleBy]: the caller's dimension ids (default: one claim per id), and a source per dimension the statements name.");
            AppendLine($"        {Extensions}.TryAddScoped<{Visibility}.IVisibilityDimensionResolver, {Visibility}.ClaimsVisibilityDimensionResolver>(services);");
            AppendLine($"        {Extensions}.TryAddScoped<{Visibility}.CallerVisibility>(services);");
            foreach (var dimension in model.VisibilityDimensions)
                AppendLine($"        {Extensions}.TryAddEnumerable(services, global::Microsoft.Extensions.DependencyInjection.ServiceDescriptor.Singleton<{Visibility}.IVisibilityDimensionSource>("
                           + $"new {Visibility}.VisibilityDimensionSource<{dimension.Dimension}, {dimension.Key}>(\"{dimension.DimensionName}\")));");
        }

        AppendLine("        return services;");
        AppendLine("    }");
        AppendLine();
        AppendLine("    private static T? Get<T>(global::System.IServiceProvider sp) where T : class => (T?)sp.GetService(typeof(T));");
        AppendLine();
        AppendLine("    private static global::System.Collections.Generic.IEnumerable<T> All<T>(global::System.IServiceProvider sp)");
        AppendLine("        => global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetServices<T>(sp);");
        AppendLine();
        AppendLine("    /// <summary>The phases every unit of work runs, then the boundary's own (keyed by it: a module's outbox, which another boundary's saves do not feed).</summary>");
        AppendLine("    private static global::System.Collections.Generic.IEnumerable<T> Phases<T>(global::System.IServiceProvider sp, object? key)");
        AppendLine($"        => global::System.Linq.Enumerable.Concat(All<T>(sp), {Keyed}.GetKeyedServices<T>(sp, key));");
        AppendLine("}");
    }
}
