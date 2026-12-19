using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange.Models;

/// <summary>
///     A grid declared <c>[GridExport]</c> (#1142): its columns as the grid adapter reads them, the formats asked for (the bits of
///     <c>InterchangeFormat</c>: 1 JSON, 2 CSV, 4 XLSX) and the most rows a file may hold.
/// </summary>
internal sealed record GridExportModel(GridAdapterModel Grid, int Formats, int MaxRows, LocationInfo? Where);
