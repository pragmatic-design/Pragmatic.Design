using Pragmatic.Documents.Spreadsheet;

namespace Pragmatic.Documents.Csv;

/// <summary>
///     Writes CSV a row at a time, with the escaping and the formula protection of <see cref="CsvWriter" />: for a file written while its
///     rows are still being read, which <see cref="CsvWriter.Write(Stream, IReadOnlyList{string}, IReadOnlyList{IReadOnlyList{string?}}, CsvOptions?)" />
///     cannot do, since it takes them all at once.
/// </summary>
public sealed class CsvRowWriter : IDisposable
{
    private readonly StreamWriter _writer;
    private readonly CsvOptions _options;

    /// <summary>Opens the writer on <paramref name="stream" /> and writes the header row, when the options have one.</summary>
    public CsvRowWriter(Stream stream, IReadOnlyList<string> headers, CsvOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(headers);
        _options = options ?? CsvOptions.Default;
        _writer = new StreamWriter(stream, _options.Encoding, leaveOpen: true) { NewLine = _options.NewLine };
        if (_options.HasHeaders)
            WriteFields(headers, formulaProtection: false);
    }

    /// <summary>Writes one row of cells, already as text.</summary>
    public void WriteRow(IReadOnlyList<string?> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        WriteFields(cells, _options.FormulaProtection);
    }

    private void WriteFields(IReadOnlyList<string?> values, bool formulaProtection)
    {
        for (var i = 0; i < values.Count; i++)
        {
            if (i > 0) _writer.Write(_options.Delimiter);
            _writer.Write(CsvWriter.EscapeField(values[i] ?? "", _options.Delimiter, formulaProtection));
        }

        _writer.WriteLine();
    }

    /// <summary>Flushes what is written; the stream stays open.</summary>
    public void Dispose()
    {
        _writer.Flush();
        _writer.Dispose();
    }
}
