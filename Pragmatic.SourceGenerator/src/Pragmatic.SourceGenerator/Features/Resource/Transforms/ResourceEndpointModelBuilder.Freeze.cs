using System.Collections.Immutable;
using Pragmatic.SourceGenerator.Features.Endpoints.Models;
using Pragmatic.SourceGenerator.Features.Resource.Models;

namespace Pragmatic.SourceGenerator.Features.Resource.Transforms;

internal static partial class ResourceEndpointModelBuilder
{
    /// <summary>
    ///     A <c>[Freezable]</c> resource's freeze and unfreeze (#1139): POSTs on sub-routes, as Restore is, each answering with the read shape
    ///     and requiring its own permission.
    /// </summary>
    private static IEnumerable<EndpointModel> FreezeEndpoints(
        ResourceCrudModel model,
        string ns,
        string baseRoute,
        string paramName,
        string idType,
        string qualifiedEntityType,
        Func<string, AuthorizationModel> requires)
    {
        var entity = model.Resource.TypeName;
        foreach (var (kind, verb, summary) in new[]
                 {
                     ("Freeze", Core.PermissionNaming.FreezeVerb, $"Freeze a {entity}: the save refuses every write to it until it is unfrozen"),
                     ("Unfreeze", Core.PermissionNaming.UnfreezeVerb, $"Unfreeze a {entity}"),
                 })
        {
            var typeName = $"Resource{kind}{entity}Mutation";
            var dto = model.DtoFor(typeName, model.ScaffoldedReadDto);
            yield return new EndpointModel
            {
                Namespace = ns,
                TypeName = typeName,
                FullTypeName = $"global::{ns}.{typeName}",
                Accessibility = "public",
                HttpMethod = "Post",
                Route = $"{baseRoute}/{{{paramName}}}/{verb}",
                IsVoid = false,
                IsDomainAction = false,
                IsMutation = true,
                MutationEntityType = qualifiedEntityType,
                MutationModeName = "Update",
                MutationCanConflict = model.CanConflict,
                MutationResponseFactory = $"{dto.Qualified}.FromEntity",
                ResponseType = dto.Qualified,
                Authorization = requires(verb),
                SuccessStatusCode = 200,
                Summary = summary,
                Tags = ImmutableArray.Create(entity),
                HintPrefix = $"_Resource.{entity}",
                HintSuffix = kind,
                RouteParameters = ImmutableArray.Create(new RouteParameterModel
                {
                    Name = paramName,
                    PropertyName = "Id",
                    TypeName = idType,
                }),
            };
        }
    }
}
