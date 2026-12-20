using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Compositions;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Actions;
using Pragmatic.SourceGenerator.Features.Caching;
using Pragmatic.SourceGenerator.Features.Composition;
using Pragmatic.SourceGenerator.Features.Configuration;
using Pragmatic.SourceGenerator.Features.Endpoints;
using Pragmatic.SourceGenerator.Features.I18n;
using Pragmatic.SourceGenerator.Features.Mapping;
using Pragmatic.SourceGenerator.Features.Migrations;
using Pragmatic.SourceGenerator.Features.Patch;
using Pragmatic.SourceGenerator.Features.Persistence;
using Pragmatic.SourceGenerator.Features.Result;
using Pragmatic.SourceGenerator.Features.Identity;
using Pragmatic.SourceGenerator.Features.FastEnum;
using Pragmatic.SourceGenerator.Features.Jobs;
using Pragmatic.SourceGenerator.Features.Lifecycle;
using Pragmatic.SourceGenerator.Features.Manifest;
using Pragmatic.SourceGenerator.Features.Messaging;
using Pragmatic.SourceGenerator.Features.Resource;
using Pragmatic.SourceGenerator.Features.Specification;
using Pragmatic.SourceGenerator.Features.Temporal;
using Pragmatic.SourceGenerator.Features.Traits;
using Pragmatic.SourceGenerator.Features.Validation;
using Pragmatic.SourceGenerator.Features.ValueObject;

namespace Pragmatic.SourceGenerator;

/// <summary>
/// Unified Pragmatic source generator.
/// Detects which runtime packages are referenced and activates the corresponding feature pipelines.
///
/// Virtual folder convention for generated files:
///   {Feature}/{NamespaceSegment}/{Type}.{Artifact}.g.cs   (per-type)
///   {Feature}/{Prefix}.{Extension}.g.cs                   (per-assembly)
///   Metadata/{Prefix}.PragmaticManifest.g.cs              (manifest)
/// </summary>
[Generator]
public sealed class PragmaticSourceGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // Detect which features are available — ONCE per compilation.
        // The naming convention is a build property, not a reference: it joins the snapshot here so every feature reads it from one place.
        var snakeCaseNames = context.AnalyzerConfigOptionsProvider.Select(static (provider, _) =>
            provider.GlobalOptions.TryGetValue($"build_property.{DetectedFeatures.NamingConventionProperty}", out var value)
            && value.Trim().Equals("SnakeCase", StringComparison.OrdinalIgnoreCase));
        var features = context.CompilationProvider
            .Select(static (compilation, _) => FeatureDetector.Detect(compilation))
            .Combine(snakeCaseNames)
            .Select(static (pair, _) => pair.Right ? pair.Left with { SnakeCaseNames = true } : pair.Left);

        // What the consumer can express — its language version, the platform APIs it can see — also once per
        // compilation, and value-equatable so a change that leaves it the same re-renders nothing (#834).
        var platform = context.CompilationProvider
            .Select(static (compilation, _) => ConsumerPlatformDetector.Detect(compilation))
            .WithTrackingName(TrackingNames.CoreConsumerPlatform);

        // Feature modules — registered as migrations complete.
        // Each feature guards itself via the DetectedFeatures snapshot.
        var (resourceModels, resourceQueries, resourceEndpoints, resourceMutations, resourceMappings, resourceManifestTypes, resourceEngineSources) = ResourceFeature.Register(context, features);
        var traitOutput = TraitFeature.Register(context, features);
        // [RecycleBin] writes actions, routes and a job the way the traits do, and is wired beside them below.
        var recycleBin = Features.RecycleBin.RecycleBinFeature.Register(context, features);
        // [EnableUserData] (#1144): the users' profile data's actions, routes and share permission, wired beside the recycle bin's.
        var userData = Features.Persistence.UserData.UserDataFeature.Register(context, features);
        // [EnableReportQueries] and [Reportable] (#1145): the catalog a query is checked against, and the operations, wired beside the profile data's.
        var reportQueries = Features.Persistence.ReportQueries.ReportQueriesFeature.Register(context, features);
        MigrationsFeature.Register(context, features);
        // Caching contributes the [InvalidatesCache] domain-event handlers it generates, so Composition
        // can register them: a generator cannot resolve a symbol it creates in the same compilation, so
        // those handlers have to be described by whoever renders them. Registration order is irrelevant
        // to execution; it only makes the provider available below.
        var (cacheInvalidationHandlers, cachingRegistrations) = CachingFeature.Register(context, features);

        // Persistence registers BEFORE ActionsFeature so its generated entity-permission catalog
        // can resolve [RequirePermission(BookingPermissions.Entity.Op)] references in the Actions
        // pipeline — a source generator cannot resolve constants it generates itself in the same
        // compilation, so those references would otherwise fail-open (permission silently not enforced).
        // Registration order does not affect execution; it only makes the catalog provider available.
        var allProgrammaticQueries = traitOutput.Queries is not null
            ? resourceQueries.Combine(traitOutput.Queries.Value)
                .Select(static (pair, _) => pair.Left.AddRange(pair.Right))
            : resourceQueries;
        var (entityModels, persistenceRegistrations, derivedQueryEndpoints, queryModels, persistedStores, shapeSources, efCoreSchemas) = PersistenceFeature.Register(context, features, platform,
            resourceQueries: allProgrammaticQueries,
            localTraitEntities: traitOutput.TraitEntities);

        // The custom permissions the assembly declares — [assembly: Permission], [RequirePermission(Description)].
        // Their constants and the entities' CRUD ones are generated in this run, so nothing binds them here:
        // the catalogue of const path → value is built once, from the same input the permissions class is
        // rendered from, and handed to every feature that resolves a constant — roles included.
        var customPermissions = IdentityFeature.DeclaredPermissions(context);
        var customValues = customPermissions.Select(static (declared, _) =>
            declared.Select(static d => d.Value).ToImmutableArray());

        // The read of each [Audited] entity's history: an action and a route, wired beside the recycle bin's (#1137).
        var historyInput = entityModels.Combine(features);
        context.RegisterSourceOutputSafe(historyInput, static (ctx, pair) =>
        {
            if (!pair.Right.HasActions)
                return;
            foreach (var artifact in Features.Persistence.AuditHistoryActions.Files(pair.Left))
                ctx.AddSource(artifact);
        });
        var historyActions = historyInput.Select(static (pair, _) => pair.Right.HasActions
            ? Features.Persistence.AuditHistoryActions.Actions(pair.Left)
            : ImmutableArray<Features.Actions.Models.ActionModel>.Empty);
        // A route only where the host can serve one: every [Audited] entity reaches here, including in a module with actions and no endpoints.
        var historyEndpoints = historyInput.Select(static (pair, _) => pair.Right.HasActions && pair.Right.HasEndpoints
            ? Features.Persistence.AuditHistoryActions.Endpoints(pair.Left)
            : ImmutableArray<Features.Endpoints.Models.EndpointModel>.Empty);
        // Export and import (#1142): actions and routes wired the same way; the entities come back flagged, so their export and import
        // permissions reach the catalogue and the permissions class built from them below.
        var interchange = Features.Persistence.Interchange.InterchangeFeature.Register(context, features, entityModels);
        var generatedActions = recycleBin.Actions.Combine(historyActions).Select(static (pair, _) => pair.Left.AddRange(pair.Right))
            .Combine(interchange.Actions).Select(static (pair, _) => pair.Left.AddRange(pair.Right))
            .Combine(userData.Actions).Select(static (pair, _) => pair.Left.AddRange(pair.Right))
            .Combine(reportQueries.Actions).Select(static (pair, _) => pair.Left.AddRange(pair.Right));
        var permissionEntities = interchange.Entities;

        var permissionCatalog = permissionEntities.Combine(customValues)
            .Select(static (pair, _) => new EquatableArray<PermissionConstEntry>(
                PermissionCatalogBuilder.Build(pair.Left, pair.Right)));

        // What the runtime catalog lists besides the declared permissions: the entities' and the traits'.
        var generatedPermissions = permissionCatalog.Combine(traitOutput.Permissions.Combine(userData.Permissions.Combine(reportQueries.Permissions)
                    .Select(static (pair, _) => pair.Left.AsImmutableArray().AddRange(pair.Right.AsImmutableArray()).ToEquatableArray()))
                .Select(static (pair, _) => pair.Right.Count == 0
                    ? pair.Left
                    : pair.Left.AsImmutableArray().AddRange(pair.Right.AsImmutableArray()).ToEquatableArray()))
            .Select(static (pair, _) => new EquatableArray<string>(PermissionCatalogBuilder.RegistrableValues(pair.Left, pair.Right)));

        var (identityRegistrations, currentUsers, bindableUsers) =
            IdentityFeature.Register(context, features, permissionCatalog, customPermissions, generatedPermissions);

        // The one {Boundary}Permissions class per boundary: the CRUD constants and the declared ones.
        Features.Persistence.PermissionsClassFeature.Register(context, features, permissionEntities, customPermissions);

        // Only traits contribute actions now: [Resource] scaffolds mutations for the writes and
        // Single queries for the reads, so its operations reach the pipelines a hand-written one does.
        var (actionsRegistrations, derivedPermissions, localDomainModules, permissionDerivation, invokerSources, engineReads) = ActionsFeature.Register(
            context, features,
            traitActions: traitOutput.Actions is { } traitActions
                ? traitActions.Combine(generatedActions).Select(static (pair, _) => pair.Left.AddRange(pair.Right))
                : generatedActions,
            permissionCatalog: permissionCatalog,
            programmaticMutations: resourceMutations, queries: queryModels, currentUsers: bindableUsers);
        var patchManifestTypes = PatchFeature.Register(context, features, platform);


        // Declared resilience. Registered unconditionally and driven by the attributes, for the
        // same reason as redaction above and one more: what it publishes is the answer to «did
        // anybody ask for this», which a DetectedFeatures flag built from TypeExists cannot give.
        var resilienceRegistrations = Features.Resilience.ResilienceFeature.Register(context);
        var featureFlagRegistrations = Features.FeatureFlags.FeatureFlagsFeature.Register(context);
        var pdxTemplateRegistrations = Features.Documents.DocumentsFeature.Register(context);
        var validationRegistrations = ValidationFeature.Register(context, features);
        MappingFeature.Register(context, features, programmaticMappings: resourceMappings);
        // Combine resource + trait endpoints for EndpointsFeature injection
        var allProgrammaticEndpoints = traitOutput.Endpoints is not null
            ? resourceEndpoints.Combine(traitOutput.Endpoints.Value)
                .Select(static (pair, _) => pair.Left.AddRange(pair.Right))
            : resourceEndpoints;
        // …and the routes derived from specifications, which are in the same position: a model, because
        // the type they execute is written by this generator and is not a symbol anything can resolve.
        allProgrammaticEndpoints = allProgrammaticEndpoints.Combine(derivedQueryEndpoints)
            .Select(static (pair, _) => pair.Left.AddRange(pair.Right))
            .Combine(recycleBin.Endpoints)
            .Select(static (pair, _) => pair.Left.AddRange(pair.Right))
            .Combine(historyEndpoints)
            .Select(static (pair, _) => pair.Left.AddRange(pair.Right))
            .Combine(interchange.Endpoints)
            .Select(static (pair, _) => pair.Left.AddRange(pair.Right))
            .Combine(userData.Endpoints)
            .Select(static (pair, _) => pair.Left.AddRange(pair.Right))
            .Combine(reportQueries.Endpoints)
            .Select(static (pair, _) => pair.Left.AddRange(pair.Right));
        // Every type this generator creates has to describe itself to the manifest: nothing can resolve a
        // symbol that does not exist yet in the compilation being analysed.
        var allProgrammaticTypes = traitOutput.ManifestTypes is not null
            ? resourceManifestTypes.Combine(traitOutput.ManifestTypes.Value)
                .Select(static (pair, _) => pair.Left.AddRange(pair.Right))
            : resourceManifestTypes;
        // Patch DTOs are declared by the user as an empty partial record and filled in entirely by the
        // generator, so they are in the same position as the Resource and Trait DTOs above.
        allProgrammaticTypes = allProgrammaticTypes.Combine(patchManifestTypes)
            .Select(static (pair, _) => pair.Left.AddRange(pair.Right));
        var (endpointModels, endpointRegistrations, allDerivedPermissions) = EndpointsFeature.Register(context, features,
            programmaticEndpoints: allProgrammaticEndpoints,
            programmaticTypes: allProgrammaticTypes,
            permissionCatalog: permissionCatalog,
            derivedPermissions: derivedPermissions,
            derivation: permissionDerivation);
        // The queries' invokers, emitted here rather than inside Persistence, and after Actions: a
        // [RequirePermission] on a query often names a constant this generator writes, and the catalog
        // that binds it is built from the entity models Persistence has just produced — while the
        // auto-derivation posture's inputs come from Actions. The invoker needs both: it is the door
        // every caller uses, and a permission written only on the route leaves the in-process one open.
        // The user entities too: [FromCurrentUser] binds a member of one, and the invoker fills it.
        // The entities too: a query of an entity the Sql or documents engine persists reads through its repository, not EF Core's executor.
        Features.Persistence.QueryFeature.RegisterInvokers(
            context, queryModels, permissionCatalog, features, permissionDerivation, bindableUsers, entityModels);

        // The catalog of every name the posture produced — actions, mutations and queries — so a role
        // can grant them. Here and not inside Actions, because the queries are derived by Endpoints,
        // which runs after Actions and needs what Actions returns.
        var derivedPermissionRegistrations = ActionsFeature.RegisterDerivedPermissionCatalog(context, allDerivedPermissions);
        ResultFeature.Register(context, features);
        I18nFeature.Register(context, features);
        var readContractRegistrations = ReadContractFeature.Register(context);
        var rollUpRegistrations = RollUpFeature.Register(context);
        var configurationRegistrations = ConfigurationFeature.Register(context, features);
        var messagingRegistrations = MessagingFeature.Register(context, features, platform);
        // Endpoints are passed in for the request bodies this generator emits: they exist only as models,
        // never as symbols, so the JSON context cannot find them on its own. The redacted types too: the
        // redactor serializes them inside the logger, where a reflection failure under Native AOT
        // loses the entry.
        var (serializationRegistrations, jsonContextEmitted) =
            Features.Serialization.SerializationFeature.Register(context, features, endpoints: endpointModels,
                redactedTypes: Features.Redaction.RedactionFeature.JsonRoots(context));

        // Declared redaction. Registered unconditionally and driven by the attributes rather than by
        // a DetectedFeatures flag: [NotLogged] lives in Abstractions, which every module references,
        // and a map gated on a feature being "on" would reintroduce the gap it exists to close. After
        // the JSON context, because the map hands that context to the redactor when it exists.
        var redactionRegistrations = Features.Redaction.RedactionFeature.Register(context, jsonContextEmitted);
        // Endpoints are passed in because the conversion is keyed on the type that is
        // deserialized, and for an operation with body properties that is the generated {Trigger}Body
        // record rather than the operation the attribute sits on.
        var temporalRegistrations = TemporalFeature.Register(context, features, endpoints: endpointModels);
        var tenantBindingRegistrations = Features.Persistence.TenantBindingsFeature.Register(context, features);
        var featureGateRegistrations = Features.Persistence.FeatureGatesFeature.Register(context, features);
        // Endpoints are passed in for PRAG2904: whether special-category data is over-exposed cannot be
        // decided from the entity alone, only from what reaches it.
        var (privacyRegistrations, privacySources) =
            Features.Privacy.PrivacyFeature.Register(context, features, endpoints: endpointModels
                // The signed-in user's entity, for the operations that load it: Identity's to say which.
                .Combine(bindableUsers)
                .Select(static (pair, _) => Features.Privacy.Transforms.SignedInUserReach.Resolve(pair.Left, pair.Right)));

        // Manifest generation is handled inline in EndpointsFeature (pipeline compatibility)

        // Standalone features — no runtime package dependency needed
        var optionSets = Features.Persistence.OptionSets.OptionSetFeature.Register(context);
        var fastEnumRegistrations = FastEnumFeature.Register(context, optionSets);
        var (jobsRegistrations, jobServices) = JobsFeature.Register(context, platform,
            programmaticJobs: traitOutput.Jobs is { } traitJobs
                ? traitJobs.Combine(recycleBin.Jobs).Select(static (pair, _) => pair.Left.AddRange(pair.Right))
                    .Combine(interchange.Jobs).Select(static (pair, _) => pair.Left.AddRange(pair.Right))
                : recycleBin.Jobs.Combine(interchange.Jobs).Select(static (pair, _) => pair.Left.AddRange(pair.Right)));

        // Registrations these features generate into THIS compilation, for framework types declared in
        // the host project itself. They cannot travel as [assembly: PragmaticMetadata]: the attribute is
        // emitted by this same generator run, and the host reads metadata off its references only. So
        // Composition is registered after them and is handed the entry points directly — the same shape
        // as cacheInvalidationHandlers above. Registration order does not affect execution.
        // Two shapes travel this channel. Most features name a generated Add* for the host to call;
        // Actions, Endpoints and Persistence instead carry the metadata document their own template
        // writes, because the host renders those registrations inline from the models rather than
        // calling anything (see HostLocalRegistration.CreatePayload).
        var localRegistrations = Combine(validationRegistrations, identityRegistrations);
        localRegistrations = Combine(localRegistrations, messagingRegistrations);
        localRegistrations = Combine(localRegistrations, serializationRegistrations);
        localRegistrations = Combine(localRegistrations, temporalRegistrations);
        localRegistrations = Combine(localRegistrations, tenantBindingRegistrations);
        localRegistrations = Combine(localRegistrations, featureGateRegistrations);
        localRegistrations = Combine(localRegistrations, fastEnumRegistrations);
        localRegistrations = Combine(localRegistrations, redactionRegistrations);
        localRegistrations = Combine(localRegistrations, resilienceRegistrations);
        localRegistrations = Combine(localRegistrations, featureFlagRegistrations);
        localRegistrations = Combine(localRegistrations, pdxTemplateRegistrations);
        localRegistrations = Combine(localRegistrations, rollUpRegistrations);
        localRegistrations = Combine(localRegistrations, readContractRegistrations);
        localRegistrations = Combine(localRegistrations, jobsRegistrations);
        localRegistrations = Combine(localRegistrations, actionsRegistrations);
        localRegistrations = Combine(localRegistrations, derivedPermissionRegistrations);
        localRegistrations = Combine(localRegistrations, endpointRegistrations);
        localRegistrations = Combine(localRegistrations, persistenceRegistrations);
        localRegistrations = Combine(localRegistrations, cachingRegistrations);
        localRegistrations = Combine(localRegistrations, privacyRegistrations);
        localRegistrations = Combine(localRegistrations, configurationRegistrations);
        // The [TenantSource] entity's store, which the host registers in place of the empty in-memory one.
        localRegistrations = Combine(localRegistrations, Features.Persistence.TenantSourceFeature.Register(context, entityModels, features));

        // The persisted stores go the same way: the host names Add{Boundary}DbContext, {Db}Schema and
        // {Db}MigrationDbContext, which Persistence writes into this compilation only for entities.
        // The [PragmaticUser] resolvers Identity writes are services of the module like any [Service], and
        // the same channel registers them: described, because no attribute scan can find them.
        // …and so are the local identity stores Persistence writes for a user entity that owns a LocalIdentity.
        // …and the provisioners of the users created on their first sign-in (#1171).
        var localIdentityStores = LocalIdentityStoreFeature.Register(context, entityModels, features);
        var signInProvisioners = Features.Persistence.SignInProvisionerFeature.Register(context, entityModels, features);
        var generatedServices = currentUsers.Select(static (users, _) => IdentityFeature.ResolverServices(users))
            .Combine(localIdentityStores)
            .Select(static (pair, _) => new EquatableArray<Features.Composition.Models.ServiceModel>(
                pair.Left.AsImmutableArray().AddRange(pair.Right.AsImmutableArray())))
            .Combine(signInProvisioners)
            .Select(static (pair, _) => new EquatableArray<Features.Composition.Models.ServiceModel>(
                pair.Left.AsImmutableArray().AddRange(pair.Right.AsImmutableArray())));

        // The Sql engine's translation of query chains, guarded by its own symbol lookup (the engine's runtime referenced). Its inputs
        // are the call sites and the engine's own attributes, and the entities' shape as Persistence emits it: the chains over a
        // Pragmatic entity read members this generator writes, which the compilation it is handed does not have.
        // With the invokers', which write specification leaves (Spec<T>.Where) the engine compiles where it sees them: the invokers are this
        // generator's output too. Only beside a shape: without one no engine's bridge is referenced, and the empty shape is what says so.
        // The trait children the engines persist too: TraitFeature writes them, as entities the engines read off their declarations. And the
        // privacy adapters of the entities they persist, which read through Spec<T>.Where as the invokers do. And the read DTOs and queries
        // [Resource] scaffolds, which an engine compiles only where it sees them.
        // And the recycle bins' actions and purge jobs, which read the same way.
        var engineGeneratedSources = traitOutput.EngineSources.Combine(recycleBin.EngineSources)
            .Select(static (pair, _) => pair.Right.Count == 0
                ? pair.Left
                : pair.Left.AsImmutableArray().AddRange(pair.Right.AsImmutableArray()).ToEquatableArray());
        var bindingSources = shapeSources.Combine(invokerSources).Combine(engineGeneratedSources).Combine(privacySources).Combine(resourceEngineSources)
            .Select(static (pair, _) => pair.Left.Left.Left.Left.IsDefaultOrEmpty
                ? pair.Left.Left.Left.Left
                : new EquatableArray<Features.Persistence.Models.ShapeSourceModel>(pair.Left.Left.Left.Left.AsImmutableArray()
                    .AddRange(pair.Left.Left.Left.Right.AsImmutableArray()).AddRange(pair.Left.Left.Right.AsImmutableArray())
                    .AddRange(pair.Left.Right.AsImmutableArray()).AddRange(pair.Right.AsImmutableArray())));
        var sqlSchemas = Features.Persistence.Sql.SqlFeature.Register(context, bindingSources, engineReads, features);

        // Each database's schema once, with the tables of every engine that persists a boundary on it; the host migrates each
        // database that has one, so the names travel with the persisted stores.
        var schemaDatabases = Features.Persistence.SchemaFeature.Register(context, efCoreSchemas, sqlSchemas);
        // The engines' boundaries that hold [Audited] entities travel with them too: the host counts them beside EF Core's databases to
        // decide whether there is one place to read the trail from.
        var auditedEngineBoundaries = entityModels.Combine(features)
            .Select(static (pair, _) => Features.Persistence.Models.PersistedStoresModel.EngineAuditedBoundaries(pair.Left, pair.Right));
        // The engines' boundaries that hold [DataSubject] entities, for the subject registry's place, by the same count.
        var subjectEngineBoundaries = entityModels.Combine(features)
            .Select(static (pair, _) => Features.Persistence.Models.PersistedStoresModel.EngineSubjectBoundaries(pair.Left, pair.Right));
        // And every boundary an engine persists, whose session the host's database health check opens.
        var engineBoundaries = entityModels.Combine(features)
            .Select(static (pair, _) => Features.Persistence.Models.PersistedStoresModel.EnginePersistedBoundaries(pair.Left, pair.Right));
        var storesWithSchemas = persistedStores.Combine(schemaDatabases).Combine(auditedEngineBoundaries).Combine(subjectEngineBoundaries)
            .Combine(engineBoundaries)
            .Select(static (pair, _) => pair.Left.Left.Left.Left with
            {
                SchemaDatabases = pair.Left.Left.Left.Right, AuditedEngineBoundaries = pair.Left.Left.Right, SubjectEngineBoundaries = pair.Left.Right,
                EngineBoundaries = pair.Right,
            });

        // The jobs go on the other channel: JobsFeature registers each of them itself, and what was
        // missing was anyone checking what they take — a missing registration surfaced on a schedule,
        // in a background worker, as a log line.
        CompositionFeature.Register(context, features, storesWithSchemas,
            generatedEventHandlers: cacheInvalidationHandlers,
            localRegistrations: localRegistrations,
            localDomainModules: localDomainModules,
            generatedServices: generatedServices,
            servicesToValidate: jobServices);

        LifecycleEventsFeature.Register(context);
        ValueObjectFeature.Register(context);

        // [LoggerMessage] call sites bound to the Pragmatic attribute. Standalone: the attribute is the
        // whole activation condition, and nothing else in the run depends on the bodies it writes.
        Features.Logging.LogCallSiteFeature.Register(context);

        // A declared Specification<TEntity> reaches the two surfaces it is consumed through. Standalone
        // and guarded by its own symbol lookup: no ordering relationship with anything above.
        SpecificationFeature.Register(context);
        Features.Glossary.GlossaryFeature.Register(context);
        Features.Glossary.ArchitectureFeature.Register(context);
        Features.Glossary.AsyncApiFeature.Register(context);
        Features.Glossary.UseCaseCatalogFeature.Register(context);

        // The documents engine's: the [Document] types' readers and writers and the chains on DocQuery<T>, guarded the same way (the
        // engine's runtime referenced), with the same shape for Pragmatic's entities.
        Features.Persistence.Documents.DocumentsFeature.Register(context, bindingSources, features);
    }

    private static IncrementalValueProvider<EquatableArray<Features.Composition.Models.MetadataEntry>> Combine(
        IncrementalValueProvider<EquatableArray<Features.Composition.Models.MetadataEntry>> left,
        IncrementalValueProvider<EquatableArray<Features.Composition.Models.MetadataEntry>> right)
        => left.Combine(right).Select(static (pair, _) =>
            new EquatableArray<Features.Composition.Models.MetadataEntry>(
                pair.Left.AsImmutableArray().AddRange(pair.Right.AsImmutableArray())));
}
