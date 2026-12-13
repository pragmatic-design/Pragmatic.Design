using System.Collections.Immutable;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Composition;
using Pragmatic.SourceGenerator.Features.Persistence.Diagnostics;
using Pragmatic.SourceGenerator.Features.Persistence.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Templates;

namespace Pragmatic.SourceGenerator.Features.Persistence.Transforms;

/// <summary>
///     The naming convention each module was built with, as its persistence metadata records it, held against the host's (PRAG0656).
/// </summary>
/// <remarks>
///     A module names some tables and columns itself, in its own compilation, and the host names the rest: the two agree only when both ran
///     under the same <c>PragmaticNamingConvention</c>. The property is read per project, so a module outside the solution's
///     <c>Directory.Build.props</c>, or a package built elsewhere, can disagree without anything else noticing.
/// </remarks>
internal static class NamingConventionCheck
{
    private const string MetadataAttributeFullName = "Pragmatic.Composition.Attributes.PragmaticMetadataAttribute";
    private const string SnakeCase = "SnakeCase";

    /// <summary>The convention a compilation records: <c>SnakeCase</c>, or null for the default.</summary>
    public static string? Of(DetectedFeatures features) => features.SnakeCaseNames ? SnakeCase : null;

    /// <summary>The convention of every referenced module with persistence metadata; empty outside a host.</summary>
    public static EquatableArray<ModuleNamingConvention> ReadModules(Compilation compilation, CancellationToken ct)
    {
        if (compilation.Options.OutputKind is not (OutputKind.ConsoleApplication or OutputKind.WindowsApplication))
            return EquatableArray<ModuleNamingConvention>.Empty;
        if (compilation.GetTypeByMetadataName(MetadataAttributeFullName) is not { } metadataAttribute)
            return EquatableArray<ModuleNamingConvention>.Empty;

        // A package adopted with [UsePackage] was compiled without the property, and keeps its names under any convention: not a mismatch.
        var packages = EntityMetadataReader.ReadPackageAdoptions(compilation, ct);
        var modules = ImmutableArray.CreateBuilder<ModuleNamingConvention>();
        foreach (var reference in compilation.References)
        {
            ct.ThrowIfCancellationRequested();

            if (compilation.GetAssemblyOrModuleSymbol(reference) is not IAssemblySymbol assembly || EntityMetadataReader.IsFrameworkAssembly(assembly.Name)
                || packages.ContainsKey(assembly.Name))
                continue;
            if (Recorded(assembly, metadataAttribute) is { } convention)
                modules.Add(new ModuleNamingConvention(assembly.Name, convention));
        }

        return modules.ToImmutable();
    }

    /// <summary>Reports PRAG0656 for each module whose convention is not <paramref name="features" />'.</summary>
    public static void Report(SourceProductionContext context, EquatableArray<ModuleNamingConvention> modules, DetectedFeatures features)
    {
        var host = Of(features) ?? "";
        foreach (var module in modules)
        {
            if (string.Equals(module.Convention, host, StringComparison.Ordinal))
                continue;

            context.ReportDiagnostic(Diagnostic.Create(PersistenceDiagnostics.NamingConventionMismatch, Location.None,
                module.AssemblyName, Shown(module.Convention), Shown(host)));
        }
    }

    private static string Shown(string convention) => convention.Length == 0 ? "(default)" : convention;

    /// <summary>
    ///     Whether <paramref name="assembly" />'s persistence metadata records <c>SnakeCase</c>: the convention its entities' tables were named by.
    ///     A package records none.
    /// </summary>
    public static bool RecordsSnakeCase(IAssemblySymbol assembly) => Recorded(assembly, null) == SnakeCase;

    /// <summary>
    ///     The convention <paramref name="assembly" />'s persistence metadata records: empty when it records none, null when the assembly has
    ///     no persistence metadata, and so persists nothing whose names could disagree.
    /// </summary>
    private static string? Recorded(IAssemblySymbol assembly, INamedTypeSymbol? metadataAttribute)
    {
        string? recorded = null;
        foreach (var attribute in assembly.GetAttributes())
        {
            var isMetadata = metadataAttribute is null
                ? attribute.AttributeClass?.ToDisplayString() == MetadataAttributeFullName
                : SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, metadataAttribute);
            if (!isMetadata || attribute.ConstructorArguments.Length < 3)
                continue;
            if (attribute.ConstructorArguments[0].Value is not int category || category.ToString() != MetadataCategoryIds.Persistence)
                continue;
            if (attribute.ConstructorArguments[2].Value is not string json || json.Length == 0)
                continue;

            using var document = JsonDocument.Parse(json);
            var convention = document.RootElement.TryGetProperty(PersistenceMetadataTemplate.NamingConventionProperty, out var value)
                && value.ValueKind == JsonValueKind.String
                    ? value.GetString() ?? ""
                    : "";

            // One entry that records a convention is enough: every entry of an assembly comes from the same compilation.
            if (recorded is null || recorded.Length == 0)
                recorded = convention;
        }

        return recorded;
    }
}
