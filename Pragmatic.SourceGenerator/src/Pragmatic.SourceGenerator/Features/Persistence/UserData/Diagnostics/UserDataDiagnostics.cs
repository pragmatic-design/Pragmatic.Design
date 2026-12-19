using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.UserData.Diagnostics;

/// <summary>Diagnostics about an <c>[EnableUserData]</c> declaration (#1144). <c>PRAG0767</c>.</summary>
internal static class UserDataDiagnostics
{
    /// <summary>
    ///     <c>[EnableUserData]</c> on a class that is not a <c>[Boundary]</c>, or on a boundary the Sql or documents engine persists without
    ///     Pragmatic.Persistence.UserData.Engines referenced. A warning: in the first case nothing is generated, in the second every call fails
    ///     at run time, since no store is registered for the boundary.
    /// </summary>
    public static readonly DiagnosticDescriptor CannotApply = DiagnosticFactory.Warning(
        "PRAG0767",
        "The users' profile data cannot apply",
        "[EnableUserData] on '{0}': {1}",
        "Put [EnableUserData] on the [Boundary] class. A boundary on the Sql or documents engine needs Pragmatic.Persistence.UserData.Engines " +
        "referenced by its module, which registers the store over the boundary's session.");
}
