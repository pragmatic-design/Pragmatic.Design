using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange.Models;

/// <summary>
///     An entity declared <c>[Importable]</c> (#1142): the mutation a new row is created through, the one an existing row is updated through and
///     the key that tells them apart, the formats asked for, the bounds, and what the declaration got wrong.
/// </summary>
/// <param name="EntityFullTypeName">The entity, without <c>global::</c>.</param>
/// <param name="Create">The create mutation.</param>
/// <param name="Update">The update mutation; null when the import only creates.</param>
/// <param name="Key">The entity's member an update is matched on, read from the same column the create mutation fills; null without an update.</param>
/// <param name="Formats">The formats asked for, as the bits of <c>InterchangeFormat</c>.</param>
/// <param name="MaxRows">The most rows a file may hold.</param>
/// <param name="BatchSize">The rows between two reports of progress.</param>
/// <param name="JobAboveRows">Above this many rows the import runs as a job; 0 never.</param>
/// <param name="Where">The declaration, for its diagnostics.</param>
/// <param name="Problems">What the declaration got wrong, each a <c>PRAG0762</c>; with any, nothing is generated.</param>
internal sealed record ImportModel(
    string EntityFullTypeName,
    ImportMutationModel Create,
    ImportMutationModel? Update,
    ImportMemberModel? Key,
    int Formats,
    int MaxRows,
    int BatchSize,
    int JobAboveRows,
    LocationInfo? Where,
    EquatableArray<string> Problems);
