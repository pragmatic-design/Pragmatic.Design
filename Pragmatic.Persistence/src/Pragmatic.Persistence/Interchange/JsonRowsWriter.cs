using System.Text.Json;

namespace Pragmatic.Persistence.Interchange;

/// <summary>
///     Writes an export as a JSON array of objects, a row at a time: each row is written as it is read, so the file never holds more than
///     the page in hand.
/// </summary>
public sealed class JsonRowsWriter : IDisposable
{
    private readonly Utf8JsonWriter _writer;
    private readonly IReadOnlyList<string> _columns;

    /// <summary>Opens the array on <paramref name="output" />, whose objects carry <paramref name="columns" /> as their keys.</summary>
    public JsonRowsWriter(Stream output, IReadOnlyList<string> columns)
    {
        Ensure.Ensure.ThrowIfNull(output);
        Ensure.Ensure.ThrowIfNull(columns);
        _columns = columns;
        _writer = new Utf8JsonWriter(output);
        _writer.WriteStartArray();
    }

    /// <summary>Writes one row; <paramref name="values" /> are in the columns' order, and a value is written as its JSON kind.</summary>
    public void WriteRow(IReadOnlyList<object?> values)
    {
        Ensure.Ensure.ThrowIfNull(values);
        _writer.WriteStartObject();
        for (var i = 0; i < _columns.Count; i++)
        {
            _writer.WritePropertyName(_columns[i]);
            WriteValue(i < values.Count ? values[i] : null);
        }

        _writer.WriteEndObject();
    }

    private void WriteValue(object? value)
    {
        switch (value)
        {
            case null: _writer.WriteNullValue(); break;
            case bool b: _writer.WriteBooleanValue(b); break;
            case int i: _writer.WriteNumberValue(i); break;
            case long l: _writer.WriteNumberValue(l); break;
            case short s: _writer.WriteNumberValue(s); break;
            case byte b8: _writer.WriteNumberValue(b8); break;
            case decimal d: _writer.WriteNumberValue(d); break;
            case double d: _writer.WriteNumberValue(d); break;
            case float f: _writer.WriteNumberValue(f); break;
            default: _writer.WriteStringValue(ExportCell.Text(value)); break;
        }
    }

    /// <summary>Closes the array and flushes what is left.</summary>
    public void Dispose()
    {
        _writer.WriteEndArray();
        _writer.Flush();
        _writer.Dispose();
    }
}
