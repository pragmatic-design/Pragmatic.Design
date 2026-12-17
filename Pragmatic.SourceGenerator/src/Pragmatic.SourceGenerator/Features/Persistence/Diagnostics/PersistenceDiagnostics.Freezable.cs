using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Diagnostics;

/// <summary>
///     What <c>[EditableWhenFrozen]</c> cannot do (PRAG0691).
/// </summary>
internal static partial class PersistenceDiagnostics
{
    /// <summary>PRAG0691: <c>[EditableWhenFrozen]</c> on a member of a type that is not a <c>[Freezable]</c> entity.</summary>
    /// <remarks>
    ///     The attribute names an exception to a freeze. On a type that cannot be frozen there is nothing to except it from, and the author who
    ///     wrote it most likely meant the type to be freezable: without the report the record is never frozen and the attribute reads as a
    ///     promise.
    /// </remarks>
    public static readonly DiagnosticDescriptor EditableWhenFrozenWithoutFreezable = DiagnosticFactory.Warning(
        "PRAG0691",
        "[EditableWhenFrozen] needs a [Freezable] entity",
        "'{0}' is [EditableWhenFrozen], but '{1}' is not a [Freezable] entity, so it is never frozen — mark '{1}' [Freezable], "
        + "or remove the attribute",
        "[EditableWhenFrozen] marks a member a frozen record still lets the caller write, which only a [Freezable] entity has.");
}
