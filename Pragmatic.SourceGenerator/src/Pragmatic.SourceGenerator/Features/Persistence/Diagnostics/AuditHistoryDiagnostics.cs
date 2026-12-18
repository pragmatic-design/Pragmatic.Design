using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Diagnostics;

/// <summary>Diagnostics about an <c>[AuditHistory]</c> declaration (#1137). <c>PRAG0758</c>.</summary>
internal static class AuditHistoryDiagnostics
{
    /// <summary>
    ///     A member marked <c>[AuditHistory]</c> that the history records nothing of: its entity is not <c>[Audited]</c>, or it is not one value a
    ///     column holds. A warning: nothing breaks, and the declaration does nothing, which is what its author would not expect.
    /// </summary>
    public static readonly DiagnosticDescriptor NothingRecorded = DiagnosticFactory.Warning(
        "PRAG0758",
        "A member marked [AuditHistory] is not recorded",
        "'{0}.{1}' is marked [AuditHistory], and the history records nothing of it: {2}",
        "The history records the members of an [Audited] entity that hold one value: a primitive, a string, an enum, a Guid, a date or a time. " +
        "On any other member, or on an entity that is not [Audited], the attribute does nothing.");
}
