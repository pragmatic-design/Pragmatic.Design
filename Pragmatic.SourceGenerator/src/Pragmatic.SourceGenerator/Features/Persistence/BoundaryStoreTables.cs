using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence;

/// <summary>
///     The boundaries that keep one of persistence's own tables in their database: <c>__UserData</c> (<c>[EnableUserData]</c>, #1144) and
///     <c>__ReportQueries</c> (<c>[EnableReportQueries]</c>, #1145). Read together, since every place that maps one maps the other.
/// </summary>
internal sealed record BoundaryStoreTables(EquatableArray<string> UserData, EquatableArray<string> ReportQueries);
