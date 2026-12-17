using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Actions.Models;

namespace Pragmatic.SourceGenerator.Features.RecycleBin.Models;

/// <summary>One soft-deletable entity of a boundary with a recycle bin.</summary>
internal sealed record RecycleBinTypeModel
{
    /// <summary>The entity's name, which the bin shows and the restore route takes (<c>Property</c>).</summary>
    public required string TypeName { get; init; }

    /// <summary>The entity, fully qualified with <c>global::</c>.</summary>
    public required string FullTypeName { get; init; }

    /// <summary>The permission whose holder sees this type in the bin: <c>{boundary}.{entity}.read</c>.</summary>
    public required string ReadPermission { get; init; }

    /// <summary>The restore the bin dispatches to, fully qualified with <c>global::</c>; null when the boundary has none.</summary>
    public string? RestoreMutationFullTypeName { get; init; }

    /// <summary>Why <see cref="RestoreMutationFullTypeName" /> is null, for PRAG2613.</summary>
    public string? NotRestorableReason { get; init; }

    /// <summary>
    ///     The soft-deletable parents of the same boundary: a row whose parent is still deleted is left out of the bin, since it comes
    ///     back with the parent and cannot come back without it.
    /// </summary>
    public EquatableArray<RestoreParentModel> Parents { get; init; } = EquatableArray<RestoreParentModel>.Empty;

    /// <summary>
    ///     The entities of the same boundary that hold a key to this one: the purge keeps a row any of them still points at, since deleting
    ///     it for good would fail on the foreign key or, with a cascade, take a live row with it.
    /// </summary>
    public EquatableArray<RecycleBinReferrerModel> Referrers { get; init; } = EquatableArray<RecycleBinReferrerModel>.Empty;
}
