using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.UserData.Models;

/// <summary>
///     The users' profile data of one boundary (#1144): what <c>[EnableUserData]</c> on its class declares, and the names of the operations the
///     generator writes for it. Every name derives from the boundary alone.
/// </summary>
internal sealed record UserDataBoundaryModel
{
    /// <summary>The boundary class's namespace, where the operations are emitted.</summary>
    public required string Namespace { get; init; }

    /// <summary>The boundary class, fully qualified without <c>global::</c>.</summary>
    public required string BoundaryFullTypeName { get; init; }

    /// <summary>The boundary's name without its suffix (<c>Catalog</c>): the prefix of every generated type.</summary>
    public required string BoundaryShortName { get; init; }

    /// <summary>The boundary's segment in routes and permissions (<c>catalog</c>).</summary>
    public required string Slug { get; init; }

    /// <summary>Whether <c>[EnableUserData]</c> sits on a <c>[Boundary]</c> class; nothing is generated otherwise (PRAG0767).</summary>
    public required bool IsOnBoundary { get; init; }

    /// <summary>
    ///     Whether the module persists on the Sql or documents engine and does not reference Pragmatic.Persistence.UserData.Engines: the boundary's
    ///     registration adds no store, and every call fails (PRAG0767).
    /// </summary>
    public bool EngineStoreMissing { get; init; }

    /// <summary>Where the attribute is, for the diagnostic.</summary>
    public LocationInfo? LocationInfo { get; init; }

    /// <summary>The runtime the operations call (<c>UserData&lt;CatalogBoundary&gt;</c>).</summary>
    public string Service => $"global::Pragmatic.Persistence.UserData.UserData<global::{BoundaryFullTypeName}>";

    /// <summary>The route the operations are published under (<c>/api/catalog/user-data</c>).</summary>
    public string Route => $"/api/{Slug}/user-data";

    /// <summary>Who may share a document of theirs with a role or the tenant.</summary>
    public string SharePermission => $"{PermissionNaming.ToKebabCase(BoundaryShortName)}.user-data.share";

    /// <summary>The group of the boundary's interface the operations are published under.</summary>
    public string SubBoundaryName => "UserData";

    /// <summary>The name of an operation's action (<c>ListCatalogUserDataAction</c>).</summary>
    public string ActionTypeName(UserDataOperation operation) => $"{operation}{BoundaryShortName}UserDataAction";
}
