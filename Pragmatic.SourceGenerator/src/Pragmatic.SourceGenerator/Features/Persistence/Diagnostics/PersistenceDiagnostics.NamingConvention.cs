using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Diagnostics;

/// <summary>
///     A module built with a naming convention the host does not share (PRAG0656).
/// </summary>
internal static partial class PersistenceDiagnostics
{
    /// <summary>PRAG0656: a referenced module was built with a <c>PragmaticNamingConvention</c> different from the host's.</summary>
    /// <remarks>
    ///     The module wrote some names itself, in its own compilation: the tables of a TPT or TPC hierarchy, the Sql and documents engines'
    ///     tables and columns. The host writes the schema and EF Core's model. Under two conventions they name two different tables, and the
    ///     first read of one of them answers 42P01. Set the property once, in <c>Directory.Build.props</c>, so every project agrees. A package
    ///     adopted with <c>[UsePackage]</c> is not held to it: its tables keep the names the package gives them, under either convention.
    /// </remarks>
    public static readonly DiagnosticDescriptor NamingConventionMismatch = DiagnosticFactory.Error(
        "PRAG0656",
        "A module was built with a different naming convention",
        "Module '{0}' was built with PragmaticNamingConvention '{1}' and this host with '{2}': set the property once for the solution, in Directory.Build.props",
        "The names a module writes and the names the host's schema and EF Core model write are the same only under one naming convention.");
}
