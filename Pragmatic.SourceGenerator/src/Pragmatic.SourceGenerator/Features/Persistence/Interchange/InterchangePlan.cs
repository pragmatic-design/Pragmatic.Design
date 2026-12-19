using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Interchange.Diagnostics;
using Pragmatic.SourceGenerator.Features.Persistence.Interchange.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange;

/// <summary>
///     The exports and imports (#1142) the declarations ask for, each joined to its entity, with what is refused and why: one reading of the
///     declarations, for the files, the actions, the routes and the permissions alike.
/// </summary>
internal sealed class InterchangePlan
{
    private InterchangePlan(List<(EntityMetadataModel Entity, GridExportModel Export, int Offered)> exports,
        List<(EntityMetadataModel Entity, ImportModel Import, int Offered)> imports, List<Diagnostic> diagnostics)
    {
        Exports = exports;
        Imports = imports;
        Diagnostics = diagnostics;
    }

    public IReadOnlyList<(EntityMetadataModel Entity, GridExportModel Export, int Offered)> Exports { get; }

    public IReadOnlyList<(EntityMetadataModel Entity, ImportModel Import, int Offered)> Imports { get; }

    public IReadOnlyList<Diagnostic> Diagnostics { get; }

    public static InterchangePlan Build(ImmutableArray<EntityMetadataModel> entities,
        ImmutableArray<(GridExportModel? Export, InterchangeProblem? Problem)> exports, ImmutableArray<ImportModel?> imports, DetectedFeatures features)
    {
        var diagnostics = new List<Diagnostic>();
        var byName = new Dictionary<string, EntityMetadataModel>();
        foreach (var entity in entities)
            byName[entity.FullTypeName] = entity;

        var exported = new List<(EntityMetadataModel, GridExportModel, int)>();
        var claimed = new Dictionary<string, GridExportModel>();
        foreach (var (export, problem) in exports)
        {
            if (problem is not null)
                diagnostics.Add(Report(InterchangeDiagnostics.NotAnExportableGrid, problem.Where, problem.Arguments.ToArray()));
            if (export is null)
                continue;

            var name = Unqualified(export.Grid.EntityTypeFullName);
            if (!byName.TryGetValue(name, out var entity) || !InterchangeNames.Routable(entity))
            {
                diagnostics.Add(Report(InterchangeDiagnostics.NotAnExportableGrid, export.Where, export.Grid.TypeName,
                    $"'{export.Grid.EntityType}' is not an entity of a boundary declared in this module, so its export has no route"));
                continue;
            }

            if (claimed.TryGetValue(name, out var first))
            {
                diagnostics.Add(Report(InterchangeDiagnostics.TwoExportedGrids, export.Where, first.Grid.TypeName, export.Grid.TypeName, entity.TypeName));
                exported.RemoveAll(e => e.Item1.FullTypeName == name);
                continue;
            }

            claimed[name] = export;
            exported.Add((entity, export, Offered(export.Formats, export.Grid.TypeName, export.Where, features, diagnostics)));
        }

        var imported = new List<(EntityMetadataModel, ImportModel, int)>();
        foreach (var import in imports)
        {
            if (import is null)
                continue;

            var entity = byName.TryGetValue(import.EntityFullTypeName, out var found) ? found : null;
            var simple = entity?.TypeName ?? import.EntityFullTypeName;
            foreach (var problem in import.Problems)
                diagnostics.Add(Report(InterchangeDiagnostics.NotImportable, import.Where, simple, problem));
            if (import.Problems.Length > 0)
                continue;
            if (entity is null || !InterchangeNames.Routable(entity))
            {
                diagnostics.Add(Report(InterchangeDiagnostics.NotImportable, import.Where, simple,
                    "it is not an entity of a boundary declared in this module, so its import has no route"));
                continue;
            }

            if (import.Update is not null && !KeyCompiled(entity, features))
            {
                diagnostics.Add(Report(InterchangeDiagnostics.NotImportable, import.Where, simple,
                    "the module references more than one persistence engine and its boundary names none, so no engine compiles the key lookup"));
                continue;
            }

            if (import.JobAboveRows > 0 && !(features.HasJobs && features.HasStorage))
            {
                var missing = !features.HasJobs && !features.HasStorage ? "Pragmatic.Jobs and Pragmatic.Storage"
                    : !features.HasJobs ? "Pragmatic.Jobs" : "Pragmatic.Storage";
                diagnostics.Add(Report(InterchangeDiagnostics.JobWithoutPackages, import.Where, simple, missing));
            }

            imported.Add((entity, import, Offered(import.Formats, simple, import.Where, features, diagnostics)));
        }

        return new InterchangePlan(exported, imported, diagnostics);
    }

    /// <summary>Whether an engine of this compilation writes the entity's key lookup: EF Core's through this generator, Sql's and documents' through theirs.</summary>
    private static bool KeyCompiled(EntityMetadataModel entity, DetectedFeatures features)
        => PersistenceEngineMarker.EngineOf(entity, features) is not null;

    /// <summary>The formats offered: JSON always, CSV and XLSX when their package is referenced, PRAG0760 for one asked for without it.</summary>
    private static int Offered(int asked, string owner, LocationInfo? where, DetectedFeatures features, List<Diagnostic> diagnostics)
    {
        var offered = 1;
        if ((asked & 2) != 0)
        {
            if (features.HasDocumentsCsv)
                offered |= 2;
            else
                diagnostics.Add(Report(InterchangeDiagnostics.FormatWithoutPackage, where, owner, "CSV", "Pragmatic.Documents.Csv"));
        }

        if ((asked & 4) != 0)
        {
            if (features.HasDocumentsXlsx)
                offered |= 4;
            else
                diagnostics.Add(Report(InterchangeDiagnostics.FormatWithoutPackage, where, owner, "XLSX", "Pragmatic.Documents.Xlsx"));
        }

        return offered;
    }

    private static string Unqualified(string name) => name.StartsWith("global::", StringComparison.Ordinal) ? name.Substring(8) : name;

    private static Diagnostic Report(DiagnosticDescriptor descriptor, LocationInfo? where, params object[] arguments)
        => Diagnostic.Create(descriptor, where?.ToLocation() ?? Location.None, arguments);
}
