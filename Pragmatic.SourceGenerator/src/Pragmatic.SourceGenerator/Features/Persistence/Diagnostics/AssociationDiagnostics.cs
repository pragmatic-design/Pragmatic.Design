using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Diagnostics;

/// <summary>Diagnostics about an <c>[Associates&lt;TParent, TChild&gt;]</c> declaration (#1140). <c>PRAG0755</c>–<c>PRAG0757</c>.</summary>
internal static class AssociationDiagnostics
{
    /// <summary>
    ///     A side of a pair, or the association itself, is not an <c>[Entity]</c>. An error: a link's side is read by its key through the engine
    ///     that persists it, and the link is saved as a row.
    /// </summary>
    public static readonly DiagnosticDescriptor NotAnEntity = DiagnosticFactory.Error(
        "PRAG0755",
        "An association links a type that is not an entity",
        "'{0}' declares an association with '{1}', which is not an [Entity]",
        "An association entity and both sides of each of its pairs are entities: a link is a row, and its sides are records read by their key.");

    /// <summary>
    ///     Two types an association links share a name. An error: a link stores its sides by their type's name, so the two would be one.
    /// </summary>
    public static readonly DiagnosticDescriptor SideNameCollides = DiagnosticFactory.Error(
        "PRAG0756",
        "Two types an association links share a name",
        "'{0}' links '{1}' and '{2}', which are both stored as '{3}'",
        "A link stores each side by its type's name: two linked types with the same name could not be told apart.");

    /// <summary>More than one member is marked <c>[AssociationRole]</c>.</summary>
    public static readonly DiagnosticDescriptor RoleDeclaredTwice = DiagnosticFactory.Error(
        "PRAG0757",
        "An association has more than one role",
        "'{0}' marks more than one member [AssociationRole]: '{1}'",
        "A link has one role: the member that tells two links of the same records apart.");
}
