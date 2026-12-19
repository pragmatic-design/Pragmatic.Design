using Pragmatic.Internationalization.Providers;

namespace Pragmatic.Persistence.Interchange;

/// <summary>
///     Where each column an import reads sits in a file: under its name or under its translated header, the way an export writes it
///     (<see cref="InterchangeHeaders" />), and the headers that name no column at all, which the report lists rather than passes over.
/// </summary>
public sealed class ImportColumns
{
    private readonly Dictionary<string, int> _positions = new(StringComparer.Ordinal);

    /// <summary>The positions in <paramref name="table" /> of <paramref name="columns" />, the names the import reads, of <paramref name="entity" />.</summary>
    public ImportColumns(ImportTable table, IReadOnlyList<string> columns, IStringLocalizer? localizer, string entity)
    {
        Ensure.Ensure.ThrowIfNull(table);
        Ensure.Ensure.ThrowIfNull(columns);
        var claimed = new HashSet<int>();
        foreach (var column in columns)
        {
            var position = table.IndexOf(column);
            if (position < 0)
            {
                var header = InterchangeHeaders.Text(localizer, entity, column);
                position = header == column ? -1 : table.IndexOf(header);
            }

            _positions[column] = position;
            if (position >= 0)
                claimed.Add(position);
        }

        Unknown = table.Headers.Where((_, i) => !claimed.Contains(i)).ToList();
    }

    /// <summary>The headers of the file that name no column the import reads.</summary>
    public IReadOnlyList<string> Unknown { get; }

    /// <summary>The position of <paramref name="column" />; -1 when the file does not carry it.</summary>
    public int this[string column] => _positions.TryGetValue(column, out var position) ? position : -1;
}
