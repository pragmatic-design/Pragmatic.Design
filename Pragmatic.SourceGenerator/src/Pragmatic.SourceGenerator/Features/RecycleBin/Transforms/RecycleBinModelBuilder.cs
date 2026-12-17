using System.Collections.Immutable;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Actions.Models;
using Pragmatic.SourceGenerator.Features.Endpoints.Models;
using Pragmatic.SourceGenerator.Features.Jobs.Models;
using DependencyModel = Pragmatic.SourceGenerator.Features.Actions.Models.DependencyModel;
using Pragmatic.SourceGenerator.Features.RecycleBin.Models;
using Pragmatic.SourceGenerator.Features.RecycleBin.Templates;

namespace Pragmatic.SourceGenerator.Features.RecycleBin.Transforms;

/// <summary>
///     Describes the bin's two actions, its two routes and its purge job to the features that wire them: a generator does not see the
///     classes it writes, so <c>ActionsFeature</c>, <c>EndpointsFeature</c> and <c>JobsFeature</c> are handed their models, as the traits'
///     are.
/// </summary>
internal static class RecycleBinModelBuilder
{
    private const string Tag = "Recycle bin";

    public static ImmutableArray<ActionModel> Actions(RecycleBinModel model)
    {
        if (!model.IsOnBoundary)
            return ImmutableArray<ActionModel>.Empty;

        var boundary = $"global::{model.BoundaryFullTypeName}";
        var services = new DependencyModel { FieldName = "_services", TypeName = "global::System.IServiceProvider", IsReadOnly = true };

        var list = new ActionModel
        {
            Namespace = model.Namespace,
            TypeName = model.ListActionTypeName,
            FullTypeName = Qualified(model, model.ListActionTypeName),
            Accessibility = "public",
            IsVoid = false,
            ReturnTypeName = "global::Pragmatic.Persistence.RecycleBin.RecycleBinPage",
            BelongsToTypeName = boundary,
            Dependencies = ImmutableArray.Create(
                services,
                new DependencyModel
                {
                    FieldName = "_filterToggle",
                    TypeName = "global::Pragmatic.Persistence.Query.Filters.IQueryFilterToggle",
                    IsReadOnly = true,
                    IsOptional = true,
                }),
            InputProperties = ImmutableArray.Create(
                new ActionPropertyModel { Name = "Type", TypeName = "string?", IsRequired = false, IsNullable = true },
                new ActionPropertyModel { Name = "From", TypeName = "global::System.DateTimeOffset?", IsRequired = false, IsNullable = true },
                new ActionPropertyModel { Name = "To", TypeName = "global::System.DateTimeOffset?", IsRequired = false, IsNullable = true },
                new ActionPropertyModel { Name = "Page", TypeName = "int", IsRequired = false, DefaultValueSyntax = "1" },
                new ActionPropertyModel { Name = "PageSize", TypeName = "int", IsRequired = false, DefaultValueSyntax = "20" }),
            // Whoever may read one of the types may open the bin; the rows of each type are then filtered by its own read.
            RequireAnyPermissions = ReadPermissions(model),
        };

        // No permission of its own: the restore it calls checks the restore's, through that mutation's invoker.
        var restore = new ActionModel
        {
            Namespace = model.Namespace,
            TypeName = model.RestoreActionTypeName,
            FullTypeName = Qualified(model, model.RestoreActionTypeName),
            Accessibility = "public",
            IsVoid = true,
            BelongsToTypeName = boundary,
            Dependencies = ImmutableArray.Create(services),
            InputProperties = ImmutableArray.Create(
                new ActionPropertyModel { Name = "Type", TypeName = "string", IsRequired = true },
                new ActionPropertyModel { Name = "Id", TypeName = "System.Guid", IsRequired = true }),
        };

        return ImmutableArray.Create(list, restore);
    }

    public static ImmutableArray<EndpointModel> Endpoints(RecycleBinModel model)
    {
        if (!model.IsOnBoundary)
            return ImmutableArray<EndpointModel>.Empty;

        var list = new EndpointModel
        {
            Namespace = model.Namespace,
            TypeName = model.ListActionTypeName,
            FullTypeName = Qualified(model, model.ListActionTypeName),
            Accessibility = "public",
            HttpMethod = "Get",
            Route = model.Route,
            IsVoid = false,
            IsDomainAction = true,
            DomainActionReturnType = "global::Pragmatic.Persistence.RecycleBin.RecycleBinPage",
            Summary = $"List what was deleted in {model.BoundaryShortName}, newest first",
            Tags = ImmutableArray.Create(Tag),
            Authorization = new AuthorizationModel { IsRequired = true, AnyPermissions = ReadPermissions(model) },
            QueryParameters = ImmutableArray.Create(
                Optional("type", "Type", "string", "null", isValueType: false),
                Optional("from", "From", "global::System.DateTimeOffset", "null", isValueType: true),
                Optional("to", "To", "global::System.DateTimeOffset", "null", isValueType: true),
                Optional("page", "Page", "int", "1", isValueType: true),
                Optional("pageSize", "PageSize", "int", "20", isValueType: true)),
            HintPrefix = $"_RecycleBin.{model.BoundaryShortName}",
            HintSuffix = "List",
        };

        var restore = new EndpointModel
        {
            Namespace = model.Namespace,
            TypeName = model.RestoreActionTypeName,
            FullTypeName = Qualified(model, model.RestoreActionTypeName),
            Accessibility = "public",
            HttpMethod = "Post",
            Route = $"{model.Route}/{{type}}/{{id}}/restore",
            IsVoid = true,
            IsDomainAction = true,
            IsVoidDomainAction = true,
            SuccessStatusCode = 204,
            Summary = $"Restore a row from the recycle bin of {model.BoundaryShortName}",
            Tags = ImmutableArray.Create(Tag),
            // Signed in, and nothing more here: the restore the action calls refuses without its own permission.
            Authorization = new AuthorizationModel { IsRequired = true },
            RouteParameters = ImmutableArray.Create(
                new RouteParameterModel { Name = "type", PropertyName = "Type", TypeName = "string" },
                new RouteParameterModel { Name = "id", PropertyName = "Id", TypeName = "Guid" }),
            HintPrefix = $"_RecycleBin.{model.BoundaryShortName}",
            HintSuffix = "Restore",
        };

        return ImmutableArray.Create(list, restore);
    }

    public static JobModel? PurgeJob(RecycleBinModel model)
    {
        if (!model.HasPurge || model.PurgeHasNoScheduler)
            return null;

        return new JobModel
        {
            Namespace = model.Namespace,
            TypeName = model.PurgeJobTypeName,
            Accessibility = "public",
            TypeKind = "class",
            IsPartial = true,
            IsRecurring = true,
            CronExpression = model.PurgeCron,
            RecurringJobId = RecycleBinPurgeJobTemplate.JobId(model),
            ImplementsJobInterface = true,
            // MisfirePolicy.RunOnce (= 0): a purge missed while the host was down still happens, once.
            MisfirePolicy = 0,
            ContinuationImplementsJob = true,
            LocationInfo = model.LocationInfo,
        };
    }

    private static EquatableArray<string> ReadPermissions(RecycleBinModel model)
        => model.Types.Select(t => t.ReadPermission).Distinct(StringComparer.Ordinal).ToImmutableArray();

    private static string Qualified(RecycleBinModel model, string typeName)
        => string.IsNullOrEmpty(model.Namespace) ? $"global::{typeName}" : $"global::{model.Namespace}.{typeName}";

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
