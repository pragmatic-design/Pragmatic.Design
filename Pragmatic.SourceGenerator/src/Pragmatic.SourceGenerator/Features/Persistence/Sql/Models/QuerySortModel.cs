namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Models;

/// <summary>
///     A declared query's sort: its property, the order key it applies, its default direction (-1: none), and where null keys go
///     (<c>[Sort(Nulls = …)]</c>, #733: 0 the database's order, 1 first, 2 last). <paramref name="Computed" /> is the body of a key computed from the
///     row (<c>e =&gt; …</c>: the label of an option, <c>[Sort(ByLabel = true)]</c>), which the ordering takes in place of a column's key.
/// </summary>
internal sealed record QuerySortModel(string Name, string Key, int Direction, int Nulls = 0, string? Computed = null);
