using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Diagnostics;

/// <summary>
///     Diagnostics about a <c>[HasDisplayName]</c> declaration (#1136). <c>PRAG0752</c>–<c>PRAG0754</c>; the documents engine's refusal is
///     <c>PRAG3116</c>, in <c>DocDiagnostics</c>.
/// </summary>
internal static class DisplayNameDiagnostics
{
    /// <summary>
    ///     The attribute's pattern names a token past a direct relation. An error: the name is one statement over the record, its parents and its
    ///     children, run on every save and in a trigger on each table it reads, so how far it reads is fixed.
    /// </summary>
    public static readonly DiagnosticDescriptor TokenTooDeep = DiagnosticFactory.Error(
        "PRAG0752",
        "A display name token reads past a direct parent or child",
        "'{0}' names the token '@{1}', deeper than a direct parent or child: a pattern reads the record's members, a parent's members (@Parent.Member) and a child collection's count (@Children.Count)",
        "A display name is composed by one statement over the record and its direct relations.");

    /// <summary>The attribute's pattern does not parse, or names a token the entity does not have.</summary>
    public static readonly DiagnosticDescriptor UnknownToken = DiagnosticFactory.Error(
        "PRAG0753",
        "A display name pattern names no token of the entity",
        "'{0}' declares a display name pattern the entity cannot compose: '{1}'",
        "A pattern's tokens are the entity's scalar members, its direct parents' scalar members, its child collections' counts and its custom fields.");

    /// <summary>[ClassifiedBy] names a member the entity does not have.</summary>
    public static readonly DiagnosticDescriptor UnknownClassifier = DiagnosticFactory.Error(
        "PRAG0754",
        "[ClassifiedBy] names no member of the entity",
        "'{0}' is classified by '{1}', which is not a member of it",
        "The member [ClassifiedBy] names is the column a tenant's patterns are chosen by.");

    /// <summary>The descriptor whose id is <paramref name="id" />.</summary>
    public static DiagnosticDescriptor ById(string id) => id switch
    {
        "PRAG0752" => TokenTooDeep,
        "PRAG0753" => UnknownToken,
        _ => UnknownClassifier,
    };
}
