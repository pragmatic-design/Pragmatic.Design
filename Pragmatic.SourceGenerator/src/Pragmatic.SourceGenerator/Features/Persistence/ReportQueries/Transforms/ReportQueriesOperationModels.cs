using System.Collections.Immutable;
using Pragmatic.SourceGenerator.Features.Actions.Models;
using Pragmatic.SourceGenerator.Features.Endpoints.Models;
using Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Models;
using DependencyModel = Pragmatic.SourceGenerator.Features.Actions.Models.DependencyModel;

namespace Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Transforms;

/// <summary>
///     The models <c>ActionsFeature</c> and <c>EndpointsFeature</c> build the report queries' operations from: a generator does not see the
///     classes it writes, so each is handed over here, as the profile data's are.
/// </summary>
/// <remarks>
///     Three permissions: <c>.edit</c> writes and deletes queries, <c>.publish</c> publishes a draft, <c>.run</c> reads the queries and runs a
///     published one. Which queries the caller sees is <c>ReportQueries&lt;TBoundary&gt;</c>'s decision: those of their tenant.
/// </remarks>
internal static class ReportQueriesOperationModels
{
    private const string Tag = "Reports";
    private const string Guid = "global::System.Guid";
    private const string Json = "global::System.Text.Json.JsonElement";
    private const string Entry = "global::Pragmatic.Persistence.ReportQueries.ReportQueryEntry";
    private const string Entries = "global::System.Collections.Generic.IReadOnlyList<" + Entry + ">";
    private const string RunResult = "global::Pragmatic.Persistence.ReportQueries.ReportQueryResult";

    /// <summary>The value an operation returns; null for the delete.</summary>
    public static string? ReturnType(ReportQueryOperation operation) => operation switch
    {
        ReportQueryOperation.List => Entries,
        ReportQueryOperation.Run => RunResult,
        ReportQueryOperation.Delete => null,
        _ => Entry,
    };

    /// <summary>The inputs of an operation's action, in the order its template declares them.</summary>
    public static ImmutableArray<ActionPropertyModel> Inputs(ReportQueryOperation operation) => operation switch
    {
        ReportQueryOperation.List => [],
        ReportQueryOperation.Save => [Input("Name", "string", required: true), Input("Definition", Json, required: true)],
        ReportQueryOperation.Update =>
        [
            Input("Id", Guid, required: true),
            Input("Name", "string?", nullable: true),
            Input("Definition", Json + "?", nullable: true),
        ],
        _ => [Input("Id", Guid, required: true)],
    };

    /// <summary>The permission an operation asks for.</summary>
    public static string Permission(ReportQueriesBoundaryModel model, ReportQueryOperation operation) => operation switch
    {
        ReportQueryOperation.List or ReportQueryOperation.Get or ReportQueryOperation.Run => model.RunPermission,
        ReportQueryOperation.Publish => model.PublishPermission,
        _ => model.EditPermission,
    };

    public static ImmutableArray<ActionModel> Actions(ReportQueriesBoundaryModel model)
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
            IsVoid = operation == ReportQueryOperation.Delete,
            ReturnTypeName = ReturnType(operation),
            BelongsToTypeName = $"global::{model.BoundaryFullTypeName}",
            SubBoundaryName = model.SubBoundaryName,
            Dependencies = [services],
            InputProperties = Inputs(operation),
            RequireAllPermissions = [Permission(model, operation)],
        })];
    }

    /// <summary>
    ///     <c>GET /api/{boundary}/reports</c> lists, <c>GET …/{id}</c> reads one, <c>POST …</c> saves, <c>PUT …/{id}</c> changes,
    ///     <c>POST …/{id}/publish</c> publishes, <c>GET …/{id}/run</c> runs and <c>DELETE …/{id}</c> deletes.
    /// </summary>
    public static ImmutableArray<EndpointModel> Endpoints(ReportQueriesBoundaryModel model)
    {
        if (!model.IsOnBoundary)
            return ImmutableArray<EndpointModel>.Empty;

        var id = new RouteParameterModel { Name = "id", PropertyName = "Id", TypeName = "Guid" };
        var one = $"{model.Route}/{{id}}";
        return
        [
            Endpoint(model, ReportQueryOperation.List, "Get", model.Route, "List the report queries of the caller's tenant"),
            Endpoint(model, ReportQueryOperation.Get, "Get", one, "A report query of the caller's tenant") with { RouteParameters = [id] },
            Endpoint(model, ReportQueryOperation.Save, "Post", model.Route, "Save a report query as a draft, checked against its entity's members") with
            {
                SuccessStatusCode = 201,
                BodyProperties = [Body("Name", "string", required: true), Body("Definition", Json, required: true, valueType: true)],
            },
            Endpoint(model, ReportQueryOperation.Update, "Put", one, "Change a report query's name or draft") with
            {
                RouteParameters = [id],
                BodyProperties = [Body("Name", "string?", nullable: true), Body("Definition", Json + "?", nullable: true, valueType: true)],
            },
            Endpoint(model, ReportQueryOperation.Publish, "Post", $"{one}/publish", "Publish a report query's draft, fixing its columns") with
            {
                RouteParameters = [id],
            },
            Endpoint(model, ReportQueryOperation.Run, "Get", $"{one}/run", "Run a published report query within the tenant's limits") with
            {
                RouteParameters = [id],
            },
            Endpoint(model, ReportQueryOperation.Delete, "Delete", one, "Delete a report query") with
            {
                IsVoid = true,
                IsVoidDomainAction = true,
                SuccessStatusCode = 204,
                RouteParameters = [id],
            },
        ];
    }

    /// <summary>Every operation, in the order its files are written.</summary>
    public static readonly ImmutableArray<ReportQueryOperation> AllOperations =
    [
        ReportQueryOperation.List, ReportQueryOperation.Get, ReportQueryOperation.Save, ReportQueryOperation.Update,
        ReportQueryOperation.Publish, ReportQueryOperation.Run, ReportQueryOperation.Delete,
    ];

    private static EndpointModel Endpoint(ReportQueriesBoundaryModel model, ReportQueryOperation operation, string method, string route, string summary) => new()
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
        Authorization = new AuthorizationModel { IsRequired = true, RequiredPermissions = [Permission(model, operation)] },
        HintPrefix = $"_ReportQueries.{model.BoundaryShortName}",
        HintSuffix = operation.ToString(),
    };

    private static ActionPropertyModel Input(string name, string type, bool required = false, bool nullable = false)
        => new() { Name = name, TypeName = type, IsRequired = required, IsNullable = nullable };

    private static BodyPropertyModel Body(string name, string type, bool required = false, bool nullable = false, bool valueType = false)
        => new() { Name = name, TypeName = type, IsRequired = required, IsNullable = nullable, IsValueType = valueType, IsImplicit = true };

    private static string Qualified(ReportQueriesBoundaryModel model, string typeName)
        => string.IsNullOrEmpty(model.Namespace) ? $"global::{typeName}" : $"global::{model.Namespace}.{typeName}";
}
