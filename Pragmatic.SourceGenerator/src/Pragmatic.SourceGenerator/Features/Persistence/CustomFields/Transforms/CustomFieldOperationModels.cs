using System.Collections.Immutable;
using Pragmatic.SourceGenerator.Features.Actions.Models;
using Pragmatic.SourceGenerator.Features.Endpoints.Models;
using Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Models;
using DependencyModel = Pragmatic.SourceGenerator.Features.Actions.Models.DependencyModel;

namespace Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Transforms;

/// <summary>
///     The models the other features build the definitions' operations from: the actions' invokers and dependencies (ActionsFeature), the
///     list query's handler (QueryFeature), the endpoints (EndpointsFeature). A generator does not see the classes it writes itself, so each is
///     handed over here, as the option table's are.
/// </summary>
internal static class CustomFieldOperationModels
{
    private const string Guid = "global::System.Guid";
    private const string FormFields = "global::System.Collections.Generic.IReadOnlyList<global::Pragmatic.Persistence.CustomFields.CustomFieldFormField>";

    /// <summary>The create, the update and the form, on the table's repository.</summary>
    public static ImmutableArray<ActionModel> Actions(CustomFieldTableModel table) =>
    [
        Action(table, table.CreateActionTypeName, isVoid: false, Guid, WithUnitOfWork(table),
        [
            Input("EntityType", "string", required: true),
            Input("FieldId", "string", required: true),
            Input("Kind", CustomFieldDtoShape.KindType, required: true),
            Input("Label", CustomFieldDtoShape.LabelType, required: true),
            Input("Required", "bool"),
            Input("Options", CustomFieldDtoShape.OptionsType + "?", nullable: true),
            Input("OptionSet", "string?", nullable: true),
            Input("Order", "int"),
            Input("ReadPermission", "string?", nullable: true),
            Input("WritePermission", "string?", nullable: true),
        ]),
        Action(table, table.UpdateActionTypeName, isVoid: true, null, WithUnitOfWork(table),
        [
            Input("Id", Guid, required: true),
            Input("Label", CustomFieldDtoShape.LabelType + "?", nullable: true),
            Input("Required", "bool?", nullable: true),
            Input("Options", CustomFieldDtoShape.OptionsType + "?", nullable: true),
            Input("OptionSet", "string?", nullable: true),
            Input("Order", "int?", nullable: true),
            Input("ReadPermission", "string?", nullable: true),
            Input("WritePermission", "string?", nullable: true),
        ]),
        Action(table, table.FormActionTypeName, isVoid: false, FormFields,
        [
            Repository(table),
            new DependencyModel { FieldName = "_currentUser", TypeName = "global::Pragmatic.Identity.ICurrentUser", IsOptional = true },
        ],
        [
            Input("EntityType", "string", required: true),
        ]),
    ];

    private static ImmutableArray<DependencyModel> WithUnitOfWork(CustomFieldTableModel table) =>
    [
        Repository(table),
        // Keyed by the boundary, as every engine registers it (BoundaryKeyedServices).
        new DependencyModel
        {
            FieldName = "_unitOfWork",
            TypeName = "global::Pragmatic.Persistence.Repository.IUnitOfWork",
            IsReadOnly = true,
            KeyedServiceType = table.BoundaryFullTypeName is { } keyed ? $"global::{keyed}" : null,
        },
    ];

    private static DependencyModel Repository(CustomFieldTableModel table) => new()
    {
        FieldName = "_definitions",
        TypeName = $"global::Pragmatic.Persistence.Repository.IRepository<global::{table.FullTypeName}>",
        IsReadOnly = true,
    };

    private static ActionPropertyModel Input(string name, string type, bool required = false, bool nullable = false)
        => new() { Name = name, TypeName = type, IsRequired = required, IsNullable = nullable };

    private static ActionModel Action(CustomFieldTableModel table, string typeName, bool isVoid, string? returnType,
        ImmutableArray<DependencyModel> dependencies, ImmutableArray<ActionPropertyModel> inputs) => new()
    {
        Namespace = table.Namespace,
        TypeName = typeName,
        FullTypeName = $"global::{Qualify(table, typeName)}",
        Accessibility = "public",
        IsVoid = isVoid,
        ReturnTypeName = returnType,
        BelongsToTypeName = table.BoundaryFullTypeName is { } boundary ? $"global::{boundary}" : null,
        SubBoundaryName = table.SubBoundaryName,
        Dependencies = dependencies,
        InputProperties = inputs,
    };

    /// <summary>The definitions of an entity type, in their order, paged; with an engine it reads through the table's repository.</summary>
    public static QueryModel ListQuery(CustomFieldTableModel table, bool engine) => new()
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
    ///     <c>POST /api/{boundary}/custom-fields</c> defines a field, <c>PUT …/custom-fields/{definitionId}</c> changes one, both on the manage
    ///     permission; <c>GET …/custom-fields/{entityType}</c> lists an entity type's definitions and <c>GET …/custom-fields/{entityType}/form</c>
    ///     answers a form, both on the read one.
    /// </summary>
    public static ImmutableArray<EndpointModel> Endpoints(CustomFieldTableModel table)
    {
        var manage = Permission(table.ManagePermission);
        var read = Permission(table.ReadPermission);
        return
        [
            Endpoint(table, table.CreateActionTypeName, "Post", table.Route, "Define a custom field", manage) with
            {
                IsDomainAction = true,
                DomainActionReturnType = Guid,
                SuccessStatusCode = 201,
                BodyProperties =
                [
                    Body("EntityType", "string", required: true),
                    Body("FieldId", "string", required: true),
                    Body("Kind", CustomFieldDtoShape.KindType, required: true, valueType: true),
                    Body("Label", CustomFieldDtoShape.LabelType, required: true),
                    Body("Required", "bool", valueType: true),
                    Body("Options", CustomFieldDtoShape.OptionsType + "?", nullable: true),
                    Body("OptionSet", "string?", nullable: true),
                    Body("Order", "int", valueType: true),
                    Body("ReadPermission", "string?", nullable: true),
                    Body("WritePermission", "string?", nullable: true),
                ],
            },
            Endpoint(table, table.UpdateActionTypeName, "Put", $"{table.Route}/{{definitionId}}", "Change a custom field's definition", manage) with
            {
                IsVoid = true,
                IsDomainAction = true,
                IsVoidDomainAction = true,
                SuccessStatusCode = 204,
                RouteParameters = [new RouteParameterModel { Name = "definitionId", PropertyName = "Id", TypeName = "Guid" }],
                BodyProperties =
                [
                    Body("Label", CustomFieldDtoShape.LabelType + "?", nullable: true),
                    Body("Required", "bool?", nullable: true, valueType: true),
                    Body("Options", CustomFieldDtoShape.OptionsType + "?", nullable: true),
                    Body("OptionSet", "string?", nullable: true),
                    Body("Order", "int?", nullable: true, valueType: true),
                    Body("ReadPermission", "string?", nullable: true),
                    Body("WritePermission", "string?", nullable: true),
                ],
            },
            Endpoint(table, table.ListQueryTypeName, "Get", $"{table.Route}/{{entityType}}", "List an entity type's custom fields, in their order", read) with
            {
                IsQuery = true,
                QueryEntityType = $"global::{table.FullTypeName}",
                QueryResultType = $"global::{Qualify(table, table.DtoTypeName)}",
                QueryBoundaryType = table.BoundaryFullTypeName is { } boundary ? $"global::{boundary}" : null,
                QueryIsPaged = true,
                RouteParameters = [new RouteParameterModel { Name = "entityType", PropertyName = "EntityType", TypeName = "string" }],
            },
            Endpoint(table, table.FormActionTypeName, "Get", $"{table.Route}/{{entityType}}/form", "The custom fields a form shows the caller", read) with
            {
                IsDomainAction = true,
                DomainActionReturnType = FormFields,
                SuccessStatusCode = 200,
                RouteParameters = [new RouteParameterModel { Name = "entityType", PropertyName = "EntityType", TypeName = "string" }],
            },
        ];
    }

    private static EndpointModel Endpoint(CustomFieldTableModel table, string typeName, string method, string route, string summary,
        AuthorizationModel authorization) => new()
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
        Tags = ["Custom fields"],
        Authorization = authorization,
    };

    private static BodyPropertyModel Body(string name, string type, bool required = false, bool nullable = false, bool valueType = false)
        => new() { Name = name, TypeName = type, IsRequired = required, IsNullable = nullable, IsValueType = valueType, IsImplicit = true };

    private static AuthorizationModel Permission(string permission) => new()
    {
        IsRequired = true,
        RequiredPermissions = [permission],
    };

    private static string Qualify(CustomFieldTableModel table, string typeName)
        => string.IsNullOrEmpty(table.Namespace) ? typeName : $"{table.Namespace}.{typeName}";
}
