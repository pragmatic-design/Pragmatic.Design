using System.Collections.Immutable;
using Pragmatic.SourceGenerator.Features.Actions.Models;
using Pragmatic.SourceGenerator.Features.Endpoints.Models;
using Pragmatic.SourceGenerator.Features.Jobs.Models;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Models;
using DependencyModel = Pragmatic.SourceGenerator.Features.Actions.Models.DependencyModel;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Transforms;

/// <summary>
///     The models the other features build the patterns' operations from: the set action's invoker (ActionsFeature), the list query's handler
///     (QueryFeature), the endpoints (EndpointsFeature) and the recompute job (JobsFeature). A generator does not see the classes it writes itself,
///     so each is handed over here, as the custom field table's are.
/// </summary>
internal static class DisplayNameOperationModels
{
    /// <summary>The set action, on the table's repository, the boundary's unit of work, and the scheduler or the services the recompute needs.</summary>
    public static ImmutableArray<ActionModel> Actions(DisplayNameTableModel table, bool queues) =>
    [
        new ActionModel
        {
            Namespace = table.Namespace,
            TypeName = table.SetActionTypeName,
            FullTypeName = $"global::{Qualify(table, table.SetActionTypeName)}",
            Accessibility = "public",
            IsVoid = true,
            BelongsToTypeName = table.BoundaryFullTypeName is { } boundary ? $"global::{boundary}" : null,
            SubBoundaryName = table.SubBoundaryName,
            Dependencies =
            [
                new DependencyModel
                {
                    FieldName = "_patterns",
                    TypeName = $"global::Pragmatic.Persistence.Repository.IRepository<global::{table.FullTypeName}>",
                    IsReadOnly = true,
                },
                // Keyed by the boundary, as every engine registers it (BoundaryKeyedServices).
                new DependencyModel
                {
                    FieldName = "_unitOfWork",
                    TypeName = "global::Pragmatic.Persistence.Repository.IUnitOfWork",
                    IsReadOnly = true,
                    KeyedServiceType = table.BoundaryFullTypeName is { } keyed ? $"global::{keyed}" : null,
                },
                queues
                    ? new DependencyModel { FieldName = "_jobs", TypeName = "global::Pragmatic.Jobs.IJobScheduler", IsReadOnly = true }
                    : new DependencyModel { FieldName = "_services", TypeName = "global::System.IServiceProvider", IsReadOnly = true },
            ],
            InputProperties =
            [
                Input("EntityType", "string", required: true),
                Input("Category", "string?", nullable: true),
                Input("Language", "string", required: true),
                Input("Pattern", "string", required: true),
            ],
        },
    ];

    /// <summary>The job a pattern's change schedules: on demand, no parameters.</summary>
    public static JobModel Job(DisplayNameTableModel table) => new()
    {
        Namespace = table.Namespace,
        TypeName = table.JobTypeName,
        Accessibility = "public",
        TypeKind = "class",
        IsPartial = true,
        ImplementsJobInterface = true,
        ContinuationImplementsJob = true,
    };

    /// <summary>The patterns of an entity type, by language, paged; with an engine it reads through the table's repository.</summary>
    public static QueryModel ListQuery(DisplayNameTableModel table, bool engine) => new()
    {
        Namespace = table.Namespace,
        TypeName = table.ListQueryTypeName,
        Accessibility = "public",
        TypeKind = "class",
        BoundaryTypeName = table.BoundaryFullTypeName,
        EntityTypeFullName = table.FullTypeName,
        EntityTypeName = table.TypeName,
        ResultTypeFullName = Qualify(table, table.DtoTypeName),
        ResultTypeName = table.DtoTypeName,
        ReadsThroughRepository = engine,
        Properties =
        [
            new QueryPropertyModel
            {
                PropertyName = "EntityType",
                PropertyType = "string",
                IsRequired = true,
                IsFilter = true,
                Operator = FilterOperatorKind.Equals,
                MapTo = "EntityType",
            },
            new QueryPropertyModel { PropertyName = "Page", PropertyType = "int", IsPageProperty = true },
            new QueryPropertyModel { PropertyName = "PageSize", PropertyType = "int", IsPageSizeProperty = true },
            new QueryPropertyModel
            {
                PropertyName = "LanguageSort",
                PropertyType = "SortDirection?",
                QualifiedPropertyType = "global::Pragmatic.Persistence.Query.SortDirection?",
                IsSort = true,
                DefaultSortDirection = SortDirectionKind.Ascending,
                MapTo = "Language",
            },
        ],
    };

    /// <summary>
    ///     <c>PUT /api/{boundary}/display-names/{entityType}</c> writes a pattern on the manage permission; <c>GET …/display-names/{entityType}</c>
    ///     lists an entity type's patterns on the read one.
    /// </summary>
    public static ImmutableArray<EndpointModel> Endpoints(DisplayNameTableModel table)
    {
        var entityType = new RouteParameterModel { Name = "entityType", PropertyName = "EntityType", TypeName = "string" };
        return
        [
            Endpoint(table, table.SetActionTypeName, "Put", $"{table.Route}/{{entityType}}", "Write a display name pattern, and recompute the names", table.ManagePermission) with
            {
                IsVoid = true,
                IsDomainAction = true,
                IsVoidDomainAction = true,
                SuccessStatusCode = 204,
                RouteParameters = [entityType],
                BodyProperties =
                [
                    Body("Category", "string?", nullable: true),
                    Body("Language", "string", required: true),
                    Body("Pattern", "string", required: true),
                ],
            },
            Endpoint(table, table.ListQueryTypeName, "Get", $"{table.Route}/{{entityType}}", "List an entity type's display name patterns", table.ReadPermission) with
            {
                IsQuery = true,
                QueryEntityType = $"global::{table.FullTypeName}",
                QueryResultType = $"global::{Qualify(table, table.DtoTypeName)}",
                QueryBoundaryType = table.BoundaryFullTypeName is { } boundary ? $"global::{boundary}" : null,
                QueryIsPaged = true,
                RouteParameters = [entityType],
            },
        ];
    }

    private static EndpointModel Endpoint(DisplayNameTableModel table, string typeName, string method, string route, string summary, string permission) => new()
    {
        Namespace = table.Namespace,
        TypeName = typeName,
        FullTypeName = $"global::{Qualify(table, typeName)}",
        Accessibility = "public",
        HttpMethod = method,
        Route = route,
        IsVoid = false,
        IsDomainAction = false,
        Summary = summary,
        Tags = ["Display names"],
        Authorization = new AuthorizationModel { IsRequired = true, RequiredPermissions = [permission] },
    };

    private static ActionPropertyModel Input(string name, string type, bool required = false, bool nullable = false)
        => new() { Name = name, TypeName = type, IsRequired = required, IsNullable = nullable };

    private static BodyPropertyModel Body(string name, string type, bool required = false, bool nullable = false)
        => new() { Name = name, TypeName = type, IsRequired = required, IsNullable = nullable, IsImplicit = true };

    private static string Qualify(DisplayNameTableModel table, string typeName)
        => string.IsNullOrEmpty(table.Namespace) ? typeName : $"{table.Namespace}.{typeName}";
}
