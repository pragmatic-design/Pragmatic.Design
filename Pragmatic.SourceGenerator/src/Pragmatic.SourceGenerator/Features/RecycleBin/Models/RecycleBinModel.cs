using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.RecycleBin.Models;

/// <summary>The recycle bin of one boundary: what <c>[RecycleBin]</c> on its class declares, and the entities it covers.</summary>
internal sealed record RecycleBinModel
{
    /// <summary>The boundary class's namespace, where the bin's actions and job are emitted.</summary>
    public required string Namespace { get; init; }

    /// <summary>The boundary class, fully qualified without <c>global::</c>.</summary>
    public required string BoundaryFullTypeName { get; init; }

    /// <summary>The boundary's name without its suffix (<c>Catalog</c>): the prefix of every generated type.</summary>
    public required string BoundaryShortName { get; init; }

    /// <summary>The boundary's segment in routes and permissions (<c>catalog</c>).</summary>
    public required string Slug { get; init; }

    /// <summary>The days a deleted row stays before the purge; zero for no purge.</summary>
    public required int RetentionDays { get; init; }

    /// <summary>The purge job's schedule.</summary>
    public required string PurgeCron { get; init; }

    /// <summary>The soft-deletable entities of the boundary, in declaration order.</summary>
    public required EquatableArray<RecycleBinTypeModel> Types { get; init; }

    /// <summary>Whether <c>[RecycleBin]</c> sits on a <c>[Boundary]</c> class; nothing is generated otherwise (PRAG2614).</summary>
    public required bool IsOnBoundary { get; init; }

    /// <summary>Whether a purge was asked for and Pragmatic.Jobs, which would run it, is not referenced (PRAG2614).</summary>
    public bool PurgeHasNoScheduler { get; init; }

    /// <summary>Where the attribute is, for the diagnostics.</summary>
    public LocationInfo? LocationInfo { get; init; }

    /// <summary>Whether the purge job is generated.</summary>
    public bool HasPurge => IsOnBoundary && RetentionDays > 0;

    /// <summary>The listing action.</summary>
    public string ListActionTypeName => $"List{BoundaryShortName}RecycleBinAction";

    /// <summary>The restoring action.</summary>
    public string RestoreActionTypeName => $"RestoreFrom{BoundaryShortName}RecycleBinAction";

    /// <summary>The purge job.</summary>
    public string PurgeJobTypeName => $"Purge{BoundaryShortName}RecycleBinJob";

    /// <summary>The route both actions hang from.</summary>
    public string Route => $"/api/{Slug}/recycle-bin";

    /// <summary>The configuration key that overrides <see cref="RetentionDays" />.</summary>
    public string RetentionConfigurationKey => $"Pragmatic:RecycleBin:{BoundaryShortName}:RetentionDays";
}
