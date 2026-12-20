using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence;

/// <summary>
///     Reads the set of boundary marker types carrying <c>[EnableReportQueries]</c> (#1145). Boundaries live in referenced assemblies in host
///     mode, so the attribute is read from metadata rather than <c>ForAttributeWithMetadataName</c>. Mirrors <see cref="UserDataBoundaryReader" />.
/// </summary>
internal static class ReportQueriesBoundaryReader
{
    public static EquatableArray<string> ReadEnabledBoundaries(
        Compilation compilation,
        ImmutableArray<EntityMetadataModel> entities,
        CancellationToken ct)
    {
        if (entities.IsDefaultOrEmpty)
            return EquatableArray<string>.Empty;

        var result = ImmutableArray.CreateBuilder<string>();
        foreach (var fqn in entities.Select(e => e.BoundaryTypeFullName).Where(f => !string.IsNullOrEmpty(f)).Distinct(StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            if (compilation.GetTypeByMetadataName(fqn!) is { } symbol && Enables(symbol))
                result.Add(fqn!);
        }

        result.Sort(StringComparer.Ordinal);
        return new EquatableArray<string>(result.ToImmutable());
    }

    /// <summary>Whether <paramref name="boundary" /> carries <c>[EnableReportQueries]</c>.</summary>
    public static bool Enables(INamedTypeSymbol boundary)
        => boundary.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == AttributeNames.EnableReportQueries);
}
