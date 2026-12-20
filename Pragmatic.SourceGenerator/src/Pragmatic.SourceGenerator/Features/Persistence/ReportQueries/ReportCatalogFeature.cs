using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Diagnostics;
using Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Models;
using Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Templates;
using Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.ReportQueries;

/// <summary>
///     The catalog of report queries (#1145): every <c>[Reportable]</c> member of the assembly's entities, grouped by entity, declared when the
///     assembly loads. A query is checked against it at save; the members a query may name are those the compiler saw here.
/// </summary>
internal static class ReportCatalogFeature
{
    /// <summary>The documents engine's typed run of a report plan, in Pragmatic.Persistence.ReportQueries.Engines.</summary>
    private const string DocumentsExecution = "Pragmatic.Persistence.ReportQueries.Engines.Documents.DocReportExecution";

    public static void Register(IncrementalGeneratorInitializationContext context, IncrementalValueProvider<DetectedFeatures> features)
    {
        var declarations = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeNames.Reportable,
                predicate: static (node, _) => node is PropertyDeclarationSyntax or ClassDeclarationSyntax,
                transform: ReportableTransform.Read);

        context.RegisterSourceOutputSafe(declarations, static (ctx, model) =>
        {
            foreach (var problem in model.Problems)
                ctx.ReportDiagnostic(ReportQueriesDiagnostics.CannotReport, problem.Location?.ToLocation(), problem.Member, problem.Reason);
        });

        var sources = declarations.Collect().Select(static (all, _) => Group(all));
        context.RegisterSourceOutputSafe(sources, static (ctx, grouped) =>
        {
            foreach (var duplicate in grouped.Duplicates)
                ctx.ReportDiagnostic(ReportQueriesDiagnostics.CannotReport, (Location?)null, duplicate,
                    "another member of the entity is offered under the same name: give one of them a Name");
        });

        var rootNamespace = context.CompilationProvider.Select(static (c, _) => c.AssemblyName ?? "Global");
        var documentsRun = context.CompilationProvider.Select(static (c, _) => c.GetTypeByMetadataName(DocumentsExecution) is not null);
        // The entities the documents engine compiles here: a runner sees an entity only as IEntity, so the catalog hands it the typed run.
        var documented = features.Combine(documentsRun).Select(static (pair, _) => pair.Right && pair.Left.HasPersistenceDocuments ? pair.Left : null);
        context.RegisterSourceOutputSafe(sources.Combine(rootNamespace).Combine(documented), static (ctx, pair) =>
        {
            var ((grouped, ns), features) = pair;
            var runOnDocuments = features is null
                ? []
                : grouped.Sources.Where(s => PersistenceEngineMarker.EngineOf(s.NamedEngine, features) == PersistenceEngineMarker.Documents)
                    .Select(static s => s.EntityFullName).ToEquatableArray();
            var artifact = new ReportSourcesTemplate(ns, grouped.Sources, runOnDocuments).RenderOutput();
            if (!artifact.IsEmpty)
                ctx.AddSource(artifact);
        });
    }

    private static Grouped Group(IEnumerable<ReportableModel> all)
    {
        var duplicates = new List<string>();
        var sources = all
            .GroupBy(static m => m.EntityFullName, StringComparer.Ordinal)
            .OrderBy(static g => g.Key, StringComparer.Ordinal)
            .Select(g =>
            {
                var fields = new List<ReportFieldModel>();
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var field in g.SelectMany(static m => m.Fields).OrderBy(static f => f.Name, StringComparer.Ordinal))
                {
                    if (names.Add(field.Name))
                        fields.Add(field);
                    else
                        duplicates.Add($"{g.First().EntityName}.{field.Name}");
                }

                return new ReportSourceModel(g.Key, g.First().EntityName, fields.ToEquatableArray(), g.First().NamedEngine);
            })
            .ToEquatableArray();
        return new Grouped(sources, duplicates.ToEquatableArray());
    }

    private sealed record Grouped(EquatableArray<ReportSourceModel> Sources, EquatableArray<string> Duplicates);
}
