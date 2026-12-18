using System.Collections.Immutable;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Actions.Models;
using Pragmatic.SourceGenerator.Features.Endpoints.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Templates;
using DependencyModel = Pragmatic.SourceGenerator.Features.Actions.Models.DependencyModel;

namespace Pragmatic.SourceGenerator.Features.Persistence;

/// <summary>
///     The read of each <c>[Audited]</c> entity's history (#1137): the action's file, and its model and its route's for the features that wire
///     them. A generator does not see the classes it writes, so <c>ActionsFeature</c> and <c>EndpointsFeature</c> are handed their models, as
///     the recycle bin's are.
/// </summary>
internal static class AuditHistoryActions
{
    private const string Tag = "History";
    private const string PageType = "global::Pragmatic.Persistence.Query.Results.PagedResult<global::Pragmatic.Persistence.Auditing.AuditHistoryEntry>";

    /// <summary>The changes a page holds when the caller does not say.</summary>
    public const int DefaultPageSize = 50;

    /// <summary>Whether <paramref name="entity" /> gets a history route: an <c>[Audited]</c> entity of a boundary, declared here, with no base entity.</summary>
    public static bool Applies(EntityMetadataModel entity)
        => entity is { IsValid: true, IsAudited: true, IsFromReference: false, BaseEntityFullTypeName: null }
           && !string.IsNullOrEmpty(entity.BoundaryName) && !string.IsNullOrEmpty(entity.BoundaryTypeFullName);

    public static string ActionTypeName(EntityMetadataModel entity) => $"Read{entity.TypeName}HistoryAction";

    public static string Route(EntityMetadataModel entity)
        => $"/api/{entity.BoundaryName!.ToLowerInvariant()}/{PermissionNaming.ToKebabCase(StringHelper.Pluralize(entity.TypeName))}/{{id}}/history";

    /// <summary>The entity's read permission: who may read the record may read that it changed, and each member's own permission its values.</summary>
    public static string ReadPermission(EntityMetadataModel entity)
        => PermissionNaming.ValueForEntityMember(entity.BoundaryName!.ToLowerInvariant(), entity.TypeName, PermissionNaming.ReadVerb);

    public static IEnumerable<Artifact> Files(ImmutableArray<EntityMetadataModel> entities)
    {
        foreach (var entity in entities.Where(Applies))
        {
            var artifact = new AuditHistoryActionTemplate(entity).RenderOutput();
            if (!artifact.IsEmpty)
                yield return artifact;
        }
    }

    public static ImmutableArray<ActionModel> Actions(ImmutableArray<EntityMetadataModel> entities)
        => entities.Where(Applies).Select(static entity => new ActionModel
        {
            Namespace = entity.Namespace,
            TypeName = ActionTypeName(entity),
            FullTypeName = Qualified(entity),
            Accessibility = "public",
            IsVoid = false,
            ReturnTypeName = PageType,
            BelongsToTypeName = $"global::{entity.BoundaryTypeFullName}",
            Dependencies = ImmutableArray.Create(
                new DependencyModel { FieldName = "_services", TypeName = "global::System.IServiceProvider", IsReadOnly = true },
                new DependencyModel
                {
                    FieldName = "_filterToggle",
                    TypeName = "global::Pragmatic.Persistence.Query.Filters.IQueryFilterToggle",
                    IsReadOnly = true,
                    IsOptional = true,
                }),
            InputProperties = ImmutableArray.Create(
                new ActionPropertyModel { Name = "Id", TypeName = "System.Guid", IsRequired = true },
                new ActionPropertyModel { Name = "Member", TypeName = "string?", IsRequired = false, IsNullable = true },
                new ActionPropertyModel { Name = "From", TypeName = "global::System.DateTimeOffset?", IsRequired = false, IsNullable = true },
                new ActionPropertyModel { Name = "Until", TypeName = "global::System.DateTimeOffset?", IsRequired = false, IsNullable = true },
                new ActionPropertyModel { Name = "Page", TypeName = "int", IsRequired = false, DefaultValueSyntax = "1" },
                new ActionPropertyModel { Name = "PageSize", TypeName = "int", IsRequired = false, DefaultValueSyntax = DefaultPageSize.ToString() }),
            RequireAnyPermissions = ImmutableArray.Create(ReadPermission(entity)),
        }).ToImmutableArray();

    public static ImmutableArray<EndpointModel> Endpoints(ImmutableArray<EntityMetadataModel> entities)
        => entities.Where(Applies).Select(static entity => new EndpointModel
        {
            Namespace = entity.Namespace,
            TypeName = ActionTypeName(entity),
            FullTypeName = Qualified(entity),
            Accessibility = "public",
            HttpMethod = "Get",
            Route = Route(entity),
            IsVoid = false,
            IsDomainAction = true,
            DomainActionReturnType = PageType,
            Summary = $"Read a {entity.TypeName}'s history, member by member, newest first",
            Tags = ImmutableArray.Create(Tag),
            Authorization = new AuthorizationModel { IsRequired = true, AnyPermissions = ImmutableArray.Create(ReadPermission(entity)) },
            RouteParameters = ImmutableArray.Create(new RouteParameterModel { Name = "id", PropertyName = "Id", TypeName = "Guid" }),
            QueryParameters = ImmutableArray.Create(
                Optional("member", "Member", "string", "null", isValueType: false),
                Optional("from", "From", "global::System.DateTimeOffset", "null", isValueType: true),
                Optional("until", "Until", "global::System.DateTimeOffset", "null", isValueType: true),
                Optional("page", "Page", "int", "1", isValueType: true),
                Optional("pageSize", "PageSize", "int", DefaultPageSize.ToString(), isValueType: true)),
            HintPrefix = $"_History.{entity.BoundaryName}.{entity.TypeName}",
            HintSuffix = "Read",
        }).ToImmutableArray();

    private static string Qualified(EntityMetadataModel entity)
        => string.IsNullOrEmpty(entity.Namespace) ? $"global::{ActionTypeName(entity)}" : $"global::{entity.Namespace}.{ActionTypeName(entity)}";

    private static QueryParameterModel Optional(string name, string property, string type, string fallback, bool isValueType) => new()
    {
        Name = name,
        PropertyName = property,
        TypeName = type,
        IsValueType = isValueType,
        IsInitOnly = true,
        InitOnlyFallback = fallback,
    };
}
