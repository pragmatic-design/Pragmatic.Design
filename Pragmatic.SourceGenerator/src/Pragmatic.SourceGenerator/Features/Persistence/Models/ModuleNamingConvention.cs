namespace Pragmatic.SourceGenerator.Features.Persistence.Models;

/// <summary>The naming convention a referenced module recorded in its persistence metadata.</summary>
/// <param name="AssemblyName">The module's assembly.</param>
/// <param name="Convention">Its <c>PragmaticNamingConvention</c>, or empty for the default.</param>
internal sealed record ModuleNamingConvention(string AssemblyName, string Convention);
