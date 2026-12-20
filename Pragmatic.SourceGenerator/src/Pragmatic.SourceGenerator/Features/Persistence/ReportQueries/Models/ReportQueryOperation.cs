namespace Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Models;

/// <summary>The operations an <c>[EnableReportQueries]</c> boundary publishes, each an action and a route over <c>ReportQueries&lt;TBoundary&gt;</c>.</summary>
internal enum ReportQueryOperation
{
    /// <summary>The queries of the caller's tenant.</summary>
    List,

    /// <summary>One query of the caller's tenant.</summary>
    Get,

    /// <summary>A new query, saved as a draft once checked.</summary>
    Save,

    /// <summary>A change to a query's name or draft.</summary>
    Update,

    /// <summary>The draft published: what a run reads, with its columns fixed.</summary>
    Publish,

    /// <summary>The published query run within the tenant's limits.</summary>
    Run,

    /// <summary>A query deleted.</summary>
    Delete,
}
