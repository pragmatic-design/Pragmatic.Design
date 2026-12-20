using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Models;

/// <summary>
///     The report queries of one boundary (#1145): what <c>[EnableReportQueries]</c> on its class declares, and the names of the operations the
///     generator writes for it. Every name derives from the boundary alone.
/// </summary>
internal sealed record ReportQueriesBoundaryModel
{
    /// <summary>The boundary class's namespace, where the operations are emitted.</summary>
    public required string Namespace { get; init; }

    /// <summary>The boundary class, fully qualified without <c>global::</c>.</summary>
    public required string BoundaryFullTypeName { get; init; }

    /// <summary>The boundary's name without its suffix (<c>Billing</c>): the prefix of every generated type.</summary>
    public required string BoundaryShortName { get; init; }

    /// <summary>The boundary's segment in routes (<c>billing</c>).</summary>
    public required string Slug { get; init; }

    /// <summary>Whether <c>[EnableReportQueries]</c> sits on a <c>[Boundary]</c> class; nothing is generated otherwise (PRAG0769).</summary>
    public required bool IsOnBoundary { get; init; }

    /// <summary>
    ///     Whether the module persists on the Sql or documents engine and does not reference Pragmatic.Persistence.ReportQueries.Engines: the
    ///     boundary's registration adds no store, and every call fails (PRAG0769).
    /// </summary>
    public bool EngineStoreMissing { get; init; }

    /// <summary>Where the attribute is, for the diagnostic.</summary>
    public LocationInfo? LocationInfo { get; init; }

    /// <summary>The runtime the operations call (<c>ReportQueries&lt;BillingBoundary&gt;</c>).</summary>
    public string Service => $"global::Pragmatic.Persistence.ReportQueries.ReportQueries<global::{BoundaryFullTypeName}>";

    /// <summary>The route the operations are published under (<c>/api/billing/reports</c>).</summary>
    public string Route => $"/api/{Slug}/reports";

    private string PermissionPrefix => $"{PermissionNaming.ToKebabCase(BoundaryShortName)}.reports";

    /// <summary>Who may write and delete queries.</summary>
    public string EditPermission => $"{PermissionPrefix}.edit";

    /// <summary>Who may publish a draft.</summary>
    public string PublishPermission => $"{PermissionPrefix}.publish";

    /// <summary>Who may read the queries and run a published one.</summary>
    public string RunPermission => $"{PermissionPrefix}.run";

    /// <summary>The group of the boundary's interface the operations are published under.</summary>
    public string SubBoundaryName => "Reports";

    /// <summary>The name of an operation's action (<c>RunBillingReportQueryAction</c>).</summary>
    public string ActionTypeName(ReportQueryOperation operation) => $"{operation}{BoundaryShortName}ReportQueryAction";
}
