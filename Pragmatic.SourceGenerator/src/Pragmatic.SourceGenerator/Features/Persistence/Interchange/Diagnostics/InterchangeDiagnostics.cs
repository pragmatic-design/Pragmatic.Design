using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange.Diagnostics;

/// <summary>Diagnostics about a <c>[GridExport]</c> or an <c>[Importable]</c> declaration (#1142). <c>PRAG0759</c>–<c>PRAG0763</c>.</summary>
internal static class InterchangeDiagnostics
{
    /// <summary>
    ///     A <c>[GridExport]</c> on a class that is not a DevExpress grid adapter of an entity with a repository: the export reads its rows through
    ///     the adapter's <c>LoadAsync(repository, options)</c>, which only such a grid has. An error: the route the author asked for does not exist.
    /// </summary>
    public static readonly DiagnosticDescriptor NotAnExportableGrid = DiagnosticFactory.Error(
        "PRAG0759",
        "[GridExport] needs a DevExpress grid adapter of an entity",
        "'{0}' is marked [GridExport], and no export is generated: {1}",
        "An export reads the rows a grid request selects through the grid adapter's LoadAsync(repository, options): the class needs " +
        "[GridAdapter<TEntity>(Framework = GridFramework.DevExpress)] on an entity that implements IEntity.");

    /// <summary>
    ///     A format asked for whose package the module does not reference: CSV needs <c>Pragmatic.Documents.Csv</c>, XLSX
    ///     <c>Pragmatic.Documents.Xlsx</c>. A warning: the other formats are generated, and asking for this one is refused at run time.
    /// </summary>
    public static readonly DiagnosticDescriptor FormatWithoutPackage = DiagnosticFactory.Warning(
        "PRAG0760",
        "A format is asked for without its package",
        "'{0}' asks for {1}, and the module does not reference {2}: the format is not offered",
        "JSON is always offered. CSV is offered when the module references Pragmatic.Documents.Csv, XLSX when it references " +
        "Pragmatic.Documents.Xlsx; a file asked for in a format that is not offered is refused with INTERCHANGE_REFUSED.");

    /// <summary>Two grids of one entity both marked <c>[GridExport]</c>: each would be routed at the same path. An error; neither is generated.</summary>
    public static readonly DiagnosticDescriptor TwoExportedGrids = DiagnosticFactory.Error(
        "PRAG0761",
        "Two grids of one entity are exported",
        "'{0}' and '{1}' are both marked [GridExport] on {2}, whose export has one route: mark one of them",
        "The export of an entity is routed at POST /api/{boundary}/{entities}/export, so one grid of the entity declares it.");

    /// <summary>
    ///     An <c>[Importable]</c> declaration the import cannot be generated from: the key names no member, a required member of a mutation has a
    ///     type no cell can be read as, or a mutation is not of this entity. An error; nothing is generated for the entity.
    /// </summary>
    public static readonly DiagnosticDescriptor NotImportable = DiagnosticFactory.Error(
        "PRAG0762",
        "An [Importable] declaration cannot be imported",
        "'{0}' is marked [Importable], and no import is generated: {1}",
        "An import fills the mutations' members from cells: a string, a number, a bool, a Guid, a date or a time, an enum by name. A required " +
        "member of another type cannot be filled. The key is a member of the entity that the create mutation fills, read from the same column.");

    /// <summary>
    ///     <c>JobAboveRows</c> set in a module that does not reference both <c>Pragmatic.Jobs</c> and <c>Pragmatic.Storage</c>: the job keeps its
    ///     file in storage and is scheduled through Jobs. A warning: the import runs in the request whatever its size.
    /// </summary>
    public static readonly DiagnosticDescriptor JobWithoutPackages = DiagnosticFactory.Warning(
        "PRAG0763",
        "An import asks for a job without Jobs and Storage",
        "'{0}' sets JobAboveRows, and the module does not reference {1}: every import runs in the request",
        "Above JobAboveRows rows the import keeps its file in IFileStorage and runs as a job, which needs Pragmatic.Jobs and Pragmatic.Storage.");
}
