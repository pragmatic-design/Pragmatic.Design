using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Diagnostics;

/// <summary>
///     What a relation to the target's logic key cannot do (PRAG0657).
/// </summary>
internal static partial class PersistenceDiagnostics
{
    /// <summary>PRAG0657: <c>[Relation.ManyToOne&lt;T&gt;(ToLogicKey = true)]</c> where the logic key cannot stand for the row.</summary>
    /// <remarks>
    ///     An error, because the generated key would be wrong rather than merely unusual: a key the target does not have, one that does not
    ///     identify a row, or one a feature reading the relation by the target's id would never match.
    /// </remarks>
    public static readonly DiagnosticDescriptor ToLogicKeyNotSupported = DiagnosticFactory.Error(
        "PRAG0657",
        "A relation to the logic key needs a key that stands for the row",
        "'{0}' refers to '{1}' by its logic key (ToLogicKey = true), which is not supported here: {2} — remove ToLogicKey to refer to '{1}' by its id",
        "A relation that holds the target's logic key needs a single, non-null [LogicKey] property, unique on its own, and no feature that reads the relation by the target's id.");
}
