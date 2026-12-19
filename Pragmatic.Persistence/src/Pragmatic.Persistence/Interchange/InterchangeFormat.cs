namespace Pragmatic.Persistence.Interchange;

/// <summary>
///     The file formats an entity's rows are exported to and imported from.
/// </summary>
/// <remarks>
///     JSON is always available. CSV and XLSX are generated only where the module references
///     <c>Pragmatic.Documents.Csv</c> or <c>Pragmatic.Documents.Xlsx</c>, which write and read them:
///     asking for one without its package is a diagnostic, not a format that answers 400 at run time.
/// </remarks>
[Flags]
public enum InterchangeFormat
{
    /// <summary>No format.</summary>
    None = 0,

    /// <summary>A JSON array of objects, one per row, keyed by column.</summary>
    Json = 1,

    /// <summary>RFC 4180 CSV with a header row.</summary>
    Csv = 2,

    /// <summary>An Excel workbook whose first sheet has a header row.</summary>
    Xlsx = 4,

    /// <summary>Every format.</summary>
    All = Json | Csv | Xlsx,
}
