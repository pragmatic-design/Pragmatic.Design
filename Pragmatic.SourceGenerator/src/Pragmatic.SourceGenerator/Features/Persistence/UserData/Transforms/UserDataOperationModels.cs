using System.Collections.Immutable;
using Pragmatic.SourceGenerator.Features.Actions.Models;
using Pragmatic.SourceGenerator.Features.Endpoints.Models;
using Pragmatic.SourceGenerator.Features.Persistence.UserData.Models;
using DependencyModel = Pragmatic.SourceGenerator.Features.Actions.Models.DependencyModel;

namespace Pragmatic.SourceGenerator.Features.Persistence.UserData.Transforms;

/// <summary>
///     The models <c>ActionsFeature</c> and <c>EndpointsFeature</c> build the profile data's operations from: a generator does not see the
///     classes it writes, so each is handed over here, as the custom fields' are.
/// </summary>
/// <remarks>
///     Every operation is open to whoever is signed in: which documents the caller may read or change is <c>UserData&lt;TBoundary&gt;</c>'s
///     decision (their own, or shared with them read-only). Sharing alone asks for a permission, since it shows a document to others.
/// </remarks>
internal static class UserDataOperationModels
{
    private const string Tag = "User data";
    private const string Guid = "global::System.Guid";
    private const string Json = "global::System.Text.Json.JsonElement";
    private const string Entry = "global::Pragmatic.Persistence.UserData.UserDataEntry";
    private const string Entries = "global::System.Collections.Generic.IReadOnlyList<" + Entry + ">";

    /// <summary>The value an operation returns; null for the delete.</summary>
    public static string? ReturnType(UserDataOperation operation) => operation switch
    {
        UserDataOperation.List => Entries,
        UserDataOperation.Delete => null,
        _ => Entry,
    };

    /// <summary>The inputs of an operation's action, in the order its template declares them.</summary>
    public static ImmutableArray<ActionPropertyModel> Inputs(UserDataOperation operation) => operation switch
    {
        UserDataOperation.List or UserDataOperation.Default => [Input("Kind", "string", required: true), Input("Target", "string?", nullable: true)],
        UserDataOperation.Get or UserDataOperation.Delete => [Input("Id", Guid, required: true)],
        UserDataOperation.Save =>
        [
            Input("Kind", "string", required: true),
            Input("Target", "string?", nullable: true),
            Input("Name", "string", required: true),
            Input("Payload", Json, required: true),
            Input("IsDefault", "bool"),
        ],
        UserDataOperation.Update =>
        [
            Input("Id", Guid, required: true),
            Input("Name", "string?", nullable: true),
            Input("Payload", Json + "?", nullable: true),
            Input("IsDefault", "bool?", nullable: true),
        ],
        UserDataOperation.Share => [Input("Id", Guid, required: true), Input("Role", "string?", nullable: true), Input("Tenant", "bool")],
        _ => [],
    };

    public static ImmutableArray<ActionModel> Actions(UserDataBoundaryModel model)
    {
        if (!model.IsOnBoundary)
            return ImmutableArray<ActionModel>.Empty;

        var services = new DependencyModel { FieldName = "_services", TypeName = "global::System.IServiceProvider", IsReadOnly = true };
        return [.. AllOperations.Select(operation => new ActionModel
        {
            Namespace = model.Namespace,
            TypeName = model.ActionTypeName(operation),
            FullTypeName = Qualified(model, model.ActionTypeName(operation)),
            Accessibility = "public",
            IsVoid = operation == UserDataOperation.Delete,
            ReturnTypeName = ReturnType(operation),
            BelongsToTypeName = $"global::{model.BoundaryFullTypeName}",
            SubBoundaryName = model.SubBoundaryName,
            Dependencies = [services],
            InputProperties = Inputs(operation),
            RequireAllPermissions = operation == UserDataOperation.Share ? [model.SharePermission] : [],
        })];
    }

    /// <summary>
    ///     <c>GET /api/{boundary}/user-data/{kind}</c> lists, <c>GET …/{kind}/default</c> answers the default, <c>GET …/documents/{id}</c> reads
    ///     one; <c>POST …/{kind}</c> saves, <c>PUT …/documents/{id}</c> changes, <c>POST …/documents/{id}/share</c> shares and
    ///     <c>DELETE …/documents/{id}</c> deletes. A document's routes sit under <c>documents/</c> so that no kind is read as an id.
    /// </summary>
    public static ImmutableArray<EndpointModel> Endpoints(UserDataBoundaryModel model)
    {
        if (!model.IsOnBoundary)
            return ImmutableArray<EndpointModel>.Empty;

        var signedIn = new AuthorizationModel { IsRequired = true };
        var share = new AuthorizationModel { IsRequired = true, RequiredPermissions = [model.SharePermission] };
        var kind = new RouteParameterModel { Name = "kind", PropertyName = "Kind", TypeName = "string" };
        var id = new RouteParameterModel { Name = "id", PropertyName = "Id", TypeName = "Guid" };
        var target = new QueryParameterModel
        {
            Name = "target", PropertyName = "Target", TypeName = "string", IsValueType = false, IsInitOnly = true, InitOnlyFallback = "null",
        };
        var document = $"{model.Route}/documents/{{id}}";

        return
        [
            Endpoint(model, UserDataOperation.List, "Get", $"{model.Route}/{{kind}}", "List the caller's documents of a kind, and those shared with them", signedIn) with
            {
                RouteParameters = [kind],
                QueryParameters = [target],
            },
            Endpoint(model, UserDataOperation.Default, "Get", $"{model.Route}/{{kind}}/default", "The caller's default document of a kind", signedIn) with
            {
                RouteParameters = [kind],
                QueryParameters = [target],
            },
            Endpoint(model, UserDataOperation.Get, "Get", document, "A document the caller can see", signedIn) with { RouteParameters = [id] },
            Endpoint(model, UserDataOperation.Save, "Post", $"{model.Route}/{{kind}}", "Save a document of the caller's", signedIn) with
            {
                SuccessStatusCode = 201,
                RouteParameters = [kind],
                BodyProperties =
                [
                    Body("Target", "string?", nullable: true),
                    Body("Name", "string", required: true),
                    Body("Payload", Json, required: true, valueType: true),
                    Body("IsDefault", "bool", valueType: true),
                ],
            },
            Endpoint(model, UserDataOperation.Update, "Put", document, "Change a document of the caller's", signedIn) with
            {
                RouteParameters = [id],
                BodyProperties =
                [
                    Body("Name", "string?", nullable: true),
                    Body("Payload", Json + "?", nullable: true, valueType: true),
                    Body("IsDefault", "bool?", nullable: true, valueType: true),
                ],
            },
            Endpoint(model, UserDataOperation.Share, "Post", $"{document}/share", "Share a document of the caller's, read-only, with a role or the tenant", share) with
            {
                RouteParameters = [id],
                BodyProperties = [Body("Role", "string?", nullable: true), Body("Tenant", "bool", valueType: true)],
            },
            Endpoint(model, UserDataOperation.Delete, "Delete", document, "Delete a document of the caller's", signedIn) with
            {
                IsVoid = true,
                IsVoidDomainAction = true,
                SuccessStatusCode = 204,
                RouteParameters = [id],
            },
        ];
    }

    /// <summary>Every operation, in the order its files are written.</summary>
    public static readonly ImmutableArray<UserDataOperation> AllOperations =
    [
        UserDataOperation.List, UserDataOperation.Get, UserDataOperation.Default, UserDataOperation.Save, UserDataOperation.Update,
        UserDataOperation.Share, UserDataOperation.Delete,
    ];

    private static EndpointModel Endpoint(UserDataBoundaryModel model, UserDataOperation operation, string method, string route, string summary,
        AuthorizationModel authorization) => new()
    {
        Namespace = model.Namespace,
        TypeName = model.ActionTypeName(operation),
        FullTypeName = Qualified(model, model.ActionTypeName(operation)),
        Accessibility = "public",
        HttpMethod = method,
        Route = route,
        IsVoid = false,
        IsDomainAction = true,
        DomainActionReturnType = ReturnType(operation),
        SuccessStatusCode = 200,
        Summary = summary,
        Tags = [Tag],
        Authorization = authorization,
        HintPrefix = $"_UserData.{model.BoundaryShortName}",
        HintSuffix = operation.ToString(),
    };

    private static ActionPropertyModel Input(string name, string type, bool required = false, bool nullable = false)
        => new() { Name = name, TypeName = type, IsRequired = required, IsNullable = nullable };

    private static BodyPropertyModel Body(string name, string type, bool required = false, bool nullable = false, bool valueType = false)
        => new() { Name = name, TypeName = type, IsRequired = required, IsNullable = nullable, IsValueType = valueType, IsImplicit = true };

    private static string Qualified(UserDataBoundaryModel model, string typeName)
        => string.IsNullOrEmpty(model.Namespace) ? $"global::{typeName}" : $"global::{model.Namespace}.{typeName}";
}
