using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Actions.Models;
using Pragmatic.SourceGenerator.Features.Endpoints.Models;
using Pragmatic.SourceGenerator.Features.Jobs.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Interchange.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Interchange.Templates;
using Pragmatic.SourceGenerator.Features.Persistence.Interchange.Transforms;
using Pragmatic.SourceGenerator.Features.Persistence.Models;
using DependencyModel = Pragmatic.SourceGenerator.Features.Actions.Models.DependencyModel;

namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange;

/// <summary>
///     Export and import of an entity (#1142): <c>[GridExport]</c> beside a grid adapter, <c>[Importable]</c> on an entity. It writes the actions
///     and the key lookup, and hands their models to Actions and Endpoints, which do not see the classes this generator writes; the entities it
///     returns carry the flags their permissions are generated from.
/// </summary>
internal static class InterchangeFeature
{
    public static (IncrementalValueProvider<ImmutableArray<EntityMetadataModel>> Entities,
        IncrementalValueProvider<ImmutableArray<ActionModel>> Actions,
        IncrementalValueProvider<ImmutableArray<EndpointModel>> Endpoints,
        IncrementalValueProvider<ImmutableArray<JobModel>> Jobs) Register(
            IncrementalGeneratorInitializationContext context,
            IncrementalValueProvider<DetectedFeatures> features,
            IncrementalValueProvider<ImmutableArray<EntityMetadataModel>> entityModels)
    {
        var exports = context.SyntaxProvider.ForAttributeWithMetadataName(GridExportTransform.AttributeName,
                static (node, _) => node is ClassDeclarationSyntax, GridExportTransform.Transform)
            .Collect();
        var imports = context.SyntaxProvider.ForAttributeWithMetadataName(ImportTransform.CreateOnly,
                static (node, _) => node is ClassDeclarationSyntax, ImportTransform.Transform)
            .Collect()
            .Combine(context.SyntaxProvider.ForAttributeWithMetadataName(ImportTransform.CreateAndUpdate,
                    static (node, _) => node is ClassDeclarationSyntax, ImportTransform.Transform)
                .Collect())
            .Select(static (pair, _) => pair.Left.AddRange(pair.Right));

        var input = entityModels.Combine(exports).Combine(imports).Combine(features)
            .Select(static (x, _) => new Input(x.Left.Left.Left, x.Left.Left.Right, x.Left.Right, x.Right));

        context.RegisterSourceOutputSafe(input, static (ctx, x) =>
        {
            var plan = x.Plan();
            foreach (var diagnostic in plan.Diagnostics)
                ctx.ReportDiagnostic(diagnostic);
            if (!x.Features.HasActions)
                return;

            foreach (var artifact in Files(plan, x.Features))
            {
                if (!artifact.IsEmpty)
                    ctx.AddSource(artifact);
            }
        });

        var entities = input.Select(static (x, _) => Marked(x.Entities, x.Plan()));
        var actions = input.Select(static (x, _) => x.Features.HasActions ? Actions(x.Plan(), x.Features) : ImmutableArray<ActionModel>.Empty);
        var endpoints = input.Select(static (x, _) => x.Features is { HasActions: true, HasEndpoints: true }
            ? Endpoints(x.Plan(), x.Features)
            : ImmutableArray<EndpointModel>.Empty);
        var jobs = input.Select(static (x, _) => x.Features.HasActions ? Jobs(x.Plan(), x.Features) : ImmutableArray<JobModel>.Empty);
        return (entities, actions, endpoints, jobs);
    }

    /// <summary>An import runs as a job above its threshold only where the host can run one and keep the file: otherwise PRAG0763 said why not.</summary>
    private static bool AsJob(ImportModel import, DetectedFeatures features)
        => import.JobAboveRows > 0 && features is { HasJobs: true, HasStorage: true };

    /// <summary>The import jobs, for the Jobs feature to register and give an invoker, as it does a job a class declares.</summary>
    private static ImmutableArray<JobModel> Jobs(InterchangePlan plan, DetectedFeatures features)
        => plan.Imports.Where(i => AsJob(i.Import, features))
            .Select(i => new JobModel
            {
                Namespace = i.Entity.Namespace,
                TypeName = InterchangeNames.ImportJob(i.Entity),
                Accessibility = "public",
                TypeKind = "class",
                IsPartial = true,
                HasParameters = true,
                ParameterTypeFqn = "string",
                ParameterTypeShortName = "String",
                ImplementsJobInterface = true,
                ContinuationImplementsJob = true,
            })
            .ToImmutableArray();

    private static IEnumerable<Artifact> Files(InterchangePlan plan, DetectedFeatures features)
    {
        foreach (var (entity, export, offered) in plan.Exports)
            yield return new ExportActionTemplate(entity, export, offered).RenderOutput();

        foreach (var (entity, import, offered) in plan.Imports)
        {
            var asJob = AsJob(import, features);
            yield return new ImportActionTemplate(entity, import, offered, asJob).RenderOutput();
            if (asJob)
            {
                yield return new ImportJobTemplate(entity).RenderOutput();
                yield return new ReadImportActionTemplate(entity, features.HasMultiTenancy).RenderOutput();
            }

            // The key lookup of an entity EF Core persists; the Sql and documents engines write their own, as a shape they compile.
            if (import.Key is { } key && PersistenceEngineMarker.IsEfCore(entity, features))
                yield return new ImportKeyTemplate(new ImportKeyModel(entity.Namespace, entity.TypeName, entity.FullTypeName, key.Name, key.ValueType)).RenderOutput();
        }
    }

    /// <summary>The entities, each exported or importable one flagged: its permissions class and the catalogue add its export and import permissions.</summary>
    private static ImmutableArray<EntityMetadataModel> Marked(ImmutableArray<EntityMetadataModel> entities, InterchangePlan plan)
    {
        if (plan.Exports.Count == 0 && plan.Imports.Count == 0)
            return entities;

        var exported = new HashSet<string>(plan.Exports.Select(e => e.Entity.FullTypeName));
        var importable = new HashSet<string>(plan.Imports.Select(i => i.Entity.FullTypeName));
        return entities.Select(e => exported.Contains(e.FullTypeName) || importable.Contains(e.FullTypeName)
                ? e with { IsExported = exported.Contains(e.FullTypeName), IsImportable = importable.Contains(e.FullTypeName) }
                : e)
            .ToImmutableArray();
    }

    private static ImmutableArray<ActionModel> Actions(InterchangePlan plan, DetectedFeatures features)
    {
        var builder = ImmutableArray.CreateBuilder<ActionModel>();
        foreach (var (entity, export, _) in plan.Exports)
        {
            builder.Add(Action(entity, InterchangeNames.ExportAction(entity), "global::Pragmatic.Endpoints.Responses.FileResponse", PermissionNaming.ExportVerb,
                export.Grid.HasCustomFields ? [Optional("_localizer", Localizer), Optional("_caller", "global::Pragmatic.Identity.ICurrentUser")] : [Optional("_localizer", Localizer)],
                [
                    new ActionPropertyModel { Name = "Format", TypeName = "string", IsRequired = false, DefaultValueSyntax = "\"json\"" },
                    new ActionPropertyModel { Name = "LoadOptions", TypeName = LoadOptions + "?", IsRequired = false, IsNullable = true },
                ]));
        }

        foreach (var (entity, import, _) in plan.Imports)
        {
            builder.Add(Action(entity, InterchangeNames.ImportAction(entity), RunType, PermissionNaming.ImportVerb, [Optional("_localizer", Localizer)],
                [
                    new ActionPropertyModel { Name = "FileContent", TypeName = "global::System.IO.Stream", IsRequired = false },
                    new ActionPropertyModel { Name = "FileName", TypeName = "string", IsRequired = false, DefaultValueSyntax = "\"\"" },
                    new ActionPropertyModel { Name = "FileSize", TypeName = "long", IsRequired = false },
                    new ActionPropertyModel { Name = "ContentType", TypeName = "string", IsRequired = false, DefaultValueSyntax = "\"\"" },
                    new ActionPropertyModel { Name = "DryRun", TypeName = "bool", IsRequired = false },
                ]));

            // Following an import that runs as a job takes what starting it took.
            if (AsJob(import, features))
            {
                builder.Add(Action(entity, InterchangeNames.ReadImportAction(entity), RunType, PermissionNaming.ImportVerb,
                    features.HasMultiTenancy ? [Optional("_tenant", "global::Pragmatic.MultiTenancy.ITenantContext")] : [],
                    [new ActionPropertyModel { Name = "Id", TypeName = "global::System.Guid", IsRequired = false }]));
            }
        }

        return builder.ToImmutable();
    }

    private static ImmutableArray<EndpointModel> Endpoints(InterchangePlan plan, DetectedFeatures features)
    {
        var builder = ImmutableArray.CreateBuilder<EndpointModel>();
        foreach (var (entity, export, _) in plan.Exports)
        {
            builder.Add(Endpoint(entity, InterchangeNames.ExportAction(entity), "/export", "global::Pragmatic.Endpoints.Responses.FileResponse",
                PermissionNaming.ExportVerb, $"Export the {entity.TypeName} rows a grid request selects, as a file") with
            {
                QueryParameters = ImmutableArray.Create(Optional("format", "Format", "string", "\"json\"", isValueType: false)),
                BodyProperties = ImmutableArray.Create(new BodyPropertyModel { Name = "LoadOptions", TypeName = LoadOptions, IsNullable = true }),
            });
        }

        foreach (var (entity, import, _) in plan.Imports)
        {
            builder.Add(Endpoint(entity, InterchangeNames.ImportAction(entity), "/import", RunType,
                PermissionNaming.ImportVerb, $"Import {entity.TypeName} records from a JSON, CSV or XLSX file, or judge them with dryRun") with
            {
                QueryParameters = ImmutableArray.Create(Optional("dryRun", "DryRun", "bool", "false", isValueType: true)),
                AttachmentUpload = new AttachmentUploadModel
                {
                    FileContentProperty = "FileContent",
                    FileNameProperty = "FileName",
                    FileSizeProperty = "FileSize",
                    ContentTypeProperty = "ContentType",
                    AllowedExtensions = ImmutableArray.Create(".json", ".csv", ".xlsx"),
                },
            });

            if (AsJob(import, features))
            {
                builder.Add(Endpoint(entity, InterchangeNames.ReadImportAction(entity), "/imports/{id}", RunType,
                    PermissionNaming.ImportVerb, $"Read how far an import of {entity.TypeName} records that runs as a job has got, and its report once it ends") with
                {
                    HttpMethod = "Get",
                    RouteParameters = ImmutableArray.Create(new RouteParameterModel { Name = "id", PropertyName = "Id", TypeName = "Guid" }),
                    HintSuffix = "imports",
                });
            }
        }

        return builder.ToImmutable();
    }

    private const string Localizer = "global::Pragmatic.Internationalization.Providers.IStringLocalizer";
    private const string LoadOptions = "global::Pragmatic.Persistence.Query.Adapters.DevExpressLoadOptions";
    private const string RunType = "global::Pragmatic.Persistence.Interchange.ImportRun";
    private const string Tag = "Interchange";

    private static ActionModel Action(EntityMetadataModel entity, string typeName, string returns, string verb,
        ImmutableArray<DependencyModel> dependencies, ImmutableArray<ActionPropertyModel> properties) => new()
    {
        Namespace = entity.Namespace,
        TypeName = typeName,
        FullTypeName = InterchangeNames.Qualified(entity, typeName),
        Accessibility = "public",
        IsVoid = false,
        ReturnTypeName = returns,
        BelongsToTypeName = $"global::{entity.BoundaryTypeFullName}",
        Dependencies = ImmutableArray.Create(new DependencyModel { FieldName = "_services", TypeName = "global::System.IServiceProvider", IsReadOnly = true })
            .AddRange(dependencies),
        InputProperties = properties,
        RequireAllPermissions = ImmutableArray.Create(InterchangeNames.Permission(entity, verb)),
    };

    private static DependencyModel Optional(string field, string type)
        => new() { FieldName = field, TypeName = type, IsReadOnly = true, IsOptional = true };

    private static EndpointModel Endpoint(EntityMetadataModel entity, string typeName, string suffix, string returns, string verb, string summary) => new()
    {
        Namespace = entity.Namespace,
        TypeName = typeName,
        FullTypeName = InterchangeNames.Qualified(entity, typeName),
        Accessibility = "public",
        HttpMethod = "Post",
        Route = InterchangeNames.Collection(entity) + suffix,
        IsVoid = false,
        IsDomainAction = true,
        DomainActionReturnType = returns,
        Summary = summary,
        Tags = ImmutableArray.Create(Tag),
        Authorization = new AuthorizationModel { IsRequired = true, RequiredPermissions = ImmutableArray.Create(InterchangeNames.Permission(entity, verb)) },
        HintPrefix = $"_Interchange.{entity.BoundaryName}.{entity.TypeName}",
        HintSuffix = suffix.TrimStart('/'),
    };

    private static QueryParameterModel Optional(string name, string property, string type, string fallback, bool isValueType) => new()
    {
        Name = name,
        PropertyName = property,
        TypeName = type,
        IsValueType = isValueType,
        IsInitOnly = true,
        InitOnlyFallback = fallback,
    };

    /// <summary>The feature's input; its plan is read again by each output, which is cheap beside rendering, and keeps the input equatable.</summary>
    private sealed record Input(
        ImmutableArray<EntityMetadataModel> Entities,
        ImmutableArray<(GridExportModel? Export, InterchangeProblem? Problem)> Exports,
        ImmutableArray<ImportModel?> Imports,
        DetectedFeatures Features)
    {
        public InterchangePlan Plan() => InterchangePlan.Build(Entities, Exports, Imports, Features);

        public bool Equals(Input? other)
            => other is not null && Entities.SequenceEqual(other.Entities) && Exports.SequenceEqual(other.Exports)
               && Imports.SequenceEqual(other.Imports) && Features.Equals(other.Features);

        public override int GetHashCode() => Entities.Length ^ (Exports.Length << 8) ^ (Imports.Length << 16);
    }
}
