namespace Pragmatic.Persistence.Interchange;

/// <summary>
///     One row of a file written through the entity's mutations, by the code an <c>[Importable]</c> declaration generates: its cells read as the
///     mutation's members, the record found by the declared key, the create or the update invoked in <paramref name="services" />, the row's own
///     scope. Under <paramref name="dryRun" /> the write is judged and not saved.
/// </summary>
/// <param name="row">The row's cells.</param>
/// <param name="number">The row's number in the file, 1 for the first row after the headers.</param>
/// <param name="columns">Where each column sits.</param>
/// <param name="services">The row's scope.</param>
/// <param name="dryRun">Whether the write is only judged.</param>
/// <param name="ct">Cancellation token.</param>
public delegate Task<ImportRowResult> ImportRow(
    IReadOnlyList<string?> row, int number, ImportColumns columns, IServiceProvider services, bool dryRun, CancellationToken ct);
