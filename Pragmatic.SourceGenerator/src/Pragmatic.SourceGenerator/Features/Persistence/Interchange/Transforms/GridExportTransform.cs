using Microsoft.CodeAnalysis;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Interchange.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange.Transforms;

/// <summary>
///     Reads a <c>[GridExport]</c> declaration (#1142) with the grid adapter beside it: the columns, filter and sort an export shares with the
///     grid come from the same <see cref="GridAdapterTransform" /> the adapter is generated from.
/// </summary>
internal static class GridExportTransform
{
    public const string AttributeName = "Pragmatic.Persistence.Query.Attributes.GridExportAttribute";
    private const string GridAdapter = "Pragmatic.Persistence.Query.Attributes.GridAdapterAttribute<TEntity>";

    /// <summary>The export, or why the class cannot have one.</summary>
    public static (GridExportModel? Export, InterchangeProblem? Problem) Transform(GeneratorAttributeSyntaxContext context, CancellationToken ct)
    {
        if (context.TargetSymbol is not INamedTypeSymbol type || context.Attributes.FirstOrDefault() is not { } attribute)
            return (null, null);

        var where = LocationInfo.From(attribute.ApplicationSyntaxReference?.GetSyntax(ct).GetLocation());
        var adapter = type.GetAttributes().FirstOrDefault(a => a.AttributeClass?.OriginalDefinition.ToDisplayString() == GridAdapter);
        var grid = adapter is null ? null : GridAdapterTransform.FromSymbol(type, adapter, ct);
        var why = grid is null ? "it has no [GridAdapter<TEntity>]"
            : (grid.Framework & GridFrameworkFlags.DevExpress) == 0 ? "its grid adapter is not a DevExpress one"
            : !grid.HasRepository ? $"'{grid.EntityType}' does not implement IEntity, so it has no repository to read pages from"
            : null;
        if (why is not null)
            return (null, new InterchangeProblem(where, [type.Name, why]));

        var formats = attribute.ConstructorArguments.FirstOrDefault().Value is int f ? f : 0;
        var maxRows = attribute.NamedArguments.FirstOrDefault(a => a.Key == "MaxRows").Value.Value is int max ? max : 10_000;
        return (new GridExportModel(grid!, formats, maxRows, where), null);
    }
}
