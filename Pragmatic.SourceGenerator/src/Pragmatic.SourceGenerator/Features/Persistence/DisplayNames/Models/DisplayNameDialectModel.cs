using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;

/// <summary>
///     One dialect's statements of a <c>[HasDisplayName]</c> entity, written at compile time: the generator's copy of the runtime's
///     <c>DisplayNameStatements</c>, the culture still the marker it replaces.
/// </summary>
internal sealed record DisplayNameDialectModel(
    string Dialect,
    string Recompute,
    string Read,
    string FirstBatchEnd,
    string FirstBatch,
    string NextBatchEnd,
    string NextBatch,
    EquatableArray<string> Triggers,
    EquatableArray<string> DropTriggers);
