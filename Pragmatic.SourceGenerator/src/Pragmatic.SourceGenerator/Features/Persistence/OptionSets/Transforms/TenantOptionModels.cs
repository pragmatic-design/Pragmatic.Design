using System.Collections.Immutable;
using Pragmatic.SourceGenerator.Features.Actions.Models;
using Pragmatic.SourceGenerator.Features.Endpoints.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Models;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;
using Pragmatic.SourceGenerator.Features.Traits.Models;
using DependencyModel = Pragmatic.SourceGenerator.Features.Actions.Models.DependencyModel;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

/// <summary>
///     The models the other features build the option table's plumbing from: the actions' invokers and dependencies (ActionsFeature), the list
///     query's handler (QueryFeature), the endpoints (EndpointsFeature), the table's place in the boundary's DbContext and schema. A generator
///     does not see the classes it writes itself, so each is handed over here, as the traits hand theirs.
/// </summary>
internal static class TenantOptionModels
{
    private const string Guid = "global::System.Guid";

    /// <summary>The create and the update, on the table's repository and the boundary's unit of work.</summary>
    public static ImmutableArray<ActionModel> Actions(TenantOptionTableModel table) =>
    [
        Action(table, table.CreateActionTypeName, isVoid: false,
        [
            new ActionPropertyModel { Name = "Set", TypeName = "string", IsRequired = true },
            new ActionPropertyModel { Name = "Key", TypeName = "string", IsRequired = true },
            new ActionPropertyModel { Name = "Label", TypeName = TenantOptionDtoShape.LabelType, IsRequired = true },
            new ActionPropertyModel { Name = "Order", TypeName = "int", IsRequired = false },
        ]),
        Action(table, table.UpdateActionTypeName, isVoid: true,
        [
            new ActionPropertyModel { Name = "Id", TypeName = Guid, IsRequired = true },
            new ActionPropertyModel { Name = "Label", TypeName = TenantOptionDtoShape.LabelType + "?", IsRequired = false, IsNullable = true },
            new ActionPropertyModel { Name = "Active", TypeName = "bool?", IsRequired = false, IsNullable = true },
            new ActionPropertyModel { Name = "Order", TypeName = "int?", IsRequired = false, IsNullable = true },
        ]),
    ];

    private static ActionModel Action(TenantOptionTableModel table, string typeName, bool isVoid, ImmutableArray<ActionPropertyModel> inputs) => new()
    {
        Namespace = table.Namespace,
        TypeName = typeName,
        FullTypeName = $"global::{Qualify(table, typeName)}",
        Accessibility = "public",
        IsVoid = isVoid,
        ReturnTypeName = isVoid ? null : Guid,
        BelongsToTypeName = table.BoundaryFullTypeName is { } boundary ? $"global::{boundary}" : null,
        SubBoundaryName = table.SubBoundaryName,
        Dependencies =
        [
            new DependencyModel
            {
                FieldName = "_options",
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
        ],
        InputProperties = inputs,
    };

    /// <summary>The list of a set's options, in their order, paged; with an engine it reads through the table's repository.</summary>
    public static QueryModel ListQuery(TenantOptionTableModel table, bool engine) => new()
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
                PropertyName = "Set",
                PropertyType = "string",
                IsRequired = true,
                IsFilter = true,
                Operator = FilterOperatorKind.Equals,
                MapTo = "Set",
            },
            new QueryPropertyModel { PropertyName = "Page", PropertyType = "int", IsPageProperty = true },
            new QueryPropertyModel { PropertyName = "PageSize", PropertyType = "int", IsPageSizeProperty = true },
            new QueryPropertyModel
            {
                PropertyName = "OrderSort",
                PropertyType = "SortDirection?",
                QualifiedPropertyType = "global::Pragmatic.Persistence.Query.SortDirection?",
                IsSort = true,
                DefaultSortDirection = SortDirectionKind.Ascending,
                MapTo = "Order",
            },
        ],
    };

    /// <summary>
    ///     <c>POST /api/{boundary}/options</c> adds an option, <c>PUT …/options/{optionId}</c> changes one, <c>GET …/options/{set}</c> lists a
    ///     set; the writes gated on the manage permission, the list on the read one.
    /// </summary>
    public static ImmutableArray<EndpointModel> Endpoints(TenantOptionTableModel table)
    {
        var ns = table.Namespace;
        var manage = Permission(table.ManagePermission);
        return
        [
            new EndpointModel
            {
                Namespace = ns,
                TypeName = table.CreateActionTypeName,
                FullTypeName = $"global::{Qualify(table, table.CreateActionTypeName)}",
                Accessibility = "public",
                HttpMethod = "Post",
                Route = table.Route,
                IsVoid = false,
                IsDomainAction = true,
                DomainActionReturnType = Guid,
                SuccessStatusCode = 201,
                Summary = "Add an option to a set",
                Tags = ["Options"],
                Authorization = manage,
                BodyProperties =
                [
                    new BodyPropertyModel { Name = "Set", TypeName = "string", IsRequired = true, IsImplicit = true },
                    new BodyPropertyModel { Name = "Key", TypeName = "string", IsRequired = true, IsImplicit = true },
                    new BodyPropertyModel { Name = "Label", TypeName = TenantOptionDtoShape.LabelType, IsRequired = true, IsImplicit = true },
                    new BodyPropertyModel { Name = "Order", TypeName = "int", IsValueType = true, IsImplicit = true },
                ],
            },
            new EndpointModel
            {
                Namespace = ns,
                TypeName = table.UpdateActionTypeName,
                FullTypeName = $"global::{Qualify(table, table.UpdateActionTypeName)}",
                Accessibility = "public",
                HttpMethod = "Put",
                Route = $"{table.Route}/{{optionId}}",
                IsVoid = true,
                IsDomainAction = true,
                IsVoidDomainAction = true,
                SuccessStatusCode = 204,
                Summary = "Change the label, the state or the order of an option",
                Tags = ["Options"],
                Authorization = manage,
                RouteParameters = [new RouteParameterModel { Name = "optionId", PropertyName = "Id", TypeName = "Guid" }],
                BodyProperties =
                [
                    new BodyPropertyModel { Name = "Label", TypeName = TenantOptionDtoShape.LabelType + "?", IsNullable = true, IsImplicit = true },
                    new BodyPropertyModel { Name = "Active", TypeName = "bool?", IsNullable = true, IsValueType = true, IsImplicit = true },
                    new BodyPropertyModel { Name = "Order", TypeName = "int?", IsNullable = true, IsValueType = true, IsImplicit = true },
                ],
            },
            new EndpointModel
            {
                Namespace = ns,
                TypeName = table.ListQueryTypeName,
                FullTypeName = $"global::{Qualify(table, table.ListQueryTypeName)}",
                Accessibility = "public",
                HttpMethod = "Get",
                Route = $"{table.Route}/{{set}}",
                IsVoid = false,
                IsDomainAction = false,
                IsQuery = true,
                QueryEntityType = $"global::{table.FullTypeName}",
                QueryResultType = $"global::{Qualify(table, table.DtoTypeName)}",
                QueryBoundaryType = table.BoundaryFullTypeName is { } boundary ? $"global::{boundary}" : null,
                QueryIsPaged = true,
                Summary = "List the options of a set, in their order",
                Tags = ["Options"],
                Authorization = Permission(table.ReadPermission),
                RouteParameters = [new RouteParameterModel { Name = "set", PropertyName = "Set", TypeName = "string" }],
            },
        ];
    }

    /// <summary>
    ///     The table as the boundary's DbContext and schema see it: keyed on <c>PersistenceId</c>, unique on its tenant, set and key, filtered by
    ///     the tenant where it is tenant-scoped.
    /// </summary>
    public static TraitEntityInfo EntityInfo(TenantOptionTableModel table, bool tenantScoped) => new()
    {
        TypeName = table.TypeName,
        Namespace = table.Namespace,
        BoundaryName = table.BoundaryName,
        TraitKind = "TenantOption",
        IsSoftDelete = false,
        UniqueColumns = "TenantId,Set,Key",
        IsTenantEntity = tenantScoped,
    };

    /// <summary>What the filter templates read of the table: its name and whether it belongs to a tenant.</summary>
    public static EntityMetadataModel Shape(TenantOptionTableModel table, bool tenantScoped) => new()
    {
        TypeName = table.TypeName,
        FullTypeName = table.FullTypeName,
        Namespace = table.Namespace,
        IdType = "System.Guid",
        Accessibility = "public",
        IsValid = true,
        IsFromReference = false,
        BoundaryName = table.BoundaryName,
        BoundaryTypeFullName = table.BoundaryFullTypeName,
        IsTenantEntity = tenantScoped,
    };

    private static AuthorizationModel Permission(string permission) => new()
    {
        IsRequired = true,
        RequiredPermissions = [permission],
    };

    private static string Qualify(TenantOptionTableModel table, string typeName)
        => string.IsNullOrEmpty(table.Namespace) ? typeName : $"{table.Namespace}.{typeName}";
}
