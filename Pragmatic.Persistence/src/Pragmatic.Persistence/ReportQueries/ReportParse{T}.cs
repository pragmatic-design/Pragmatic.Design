using System.Text.Json;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>Reads a filter's JSON value as the member's type; false when the value is not one.</summary>
public delegate bool ReportParse<T>(JsonElement element, out T value);
