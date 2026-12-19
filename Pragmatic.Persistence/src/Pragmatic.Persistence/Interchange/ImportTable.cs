using System.Text.Json;

namespace Pragmatic.Persistence.Interchange;

/// <summary>
///     A file as an import reads it: the headers, and each row's cells as text, in the headers' order.
/// </summary>
/// <remarks>
///     Every format becomes this before a row is read, so the mapping of a column to a member is written once per entity, not once per
///     format. A cell is text because a file is: the generated code parses it into the member's type, invariantly, and a cell that does not
///     parse is the row's problem, not the file's.
/// </remarks>
public sealed class ImportTable
{
    /// <summary>A table of these headers and rows.</summary>
    public ImportTable(IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string?>> rows)
    {
        Ensure.Ensure.ThrowIfNull(headers);
        Ensure.Ensure.ThrowIfNull(rows);
        Headers = headers;
        Rows = rows;
    }

    /// <summary>The file's headers, as written.</summary>
    public IReadOnlyList<string> Headers { get; }

    /// <summary>The data rows; a row shorter than the headers has no value in the columns it lacks.</summary>
    public IReadOnlyList<IReadOnlyList<string?>> Rows { get; }

    /// <summary>The position of the header named <paramref name="column" />, case ignored, or -1.</summary>
    public int IndexOf(string column)
    {
        for (var i = 0; i < Headers.Count; i++)
        {
            if (string.Equals(Headers[i]?.Trim(), column, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }

    /// <summary>The cell at <paramref name="column" /> of <paramref name="row" />, or <c>null</c> where the row is shorter or the column absent.</summary>
    public static string? Cell(IReadOnlyList<string?> row, int column)
        => column >= 0 && column < row.Count ? row[column] : null;

    /// <summary>
    ///     Reads a JSON array of objects: the headers are the property names in the order they first appear, and each object a row.
    /// </summary>
    /// <param name="json">The file.</param>
    /// <param name="maxRows">The most rows accepted; one more and the file is refused.</param>
    /// <returns>The table, or <c>null</c> when the file is not an array of objects or holds more than <paramref name="maxRows" /> rows.</returns>
    public static ImportTable? FromJson(Stream json, int maxRows)
    {
        Ensure.Ensure.ThrowIfNull(json);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Array || document.RootElement.GetArrayLength() > maxRows)
                return null;

            var headers = new List<string>();
            var objects = new List<JsonElement>();
            foreach (var element in document.RootElement.EnumerateArray())
            {
                if (element.ValueKind != JsonValueKind.Object)
                    return null;
                objects.Add(element);
                foreach (var property in element.EnumerateObject())
                {
                    if (!headers.Contains(property.Name, StringComparer.OrdinalIgnoreCase))
                        headers.Add(property.Name);
                }
            }

            var rows = new List<IReadOnlyList<string?>>(objects.Count);
            foreach (var element in objects)
            {
                var cells = new string?[headers.Count];
                foreach (var property in element.EnumerateObject())
                    cells[headers.FindIndex(h => string.Equals(h, property.Name, StringComparison.OrdinalIgnoreCase))] = Text(property.Value);
                rows.Add(cells);
            }

            return new ImportTable(headers, rows);
        }
    }

    private static string? Text(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        JsonValueKind.String => value.GetString(),
        JsonValueKind.True => bool.TrueString,
        JsonValueKind.False => bool.FalseString,
        JsonValueKind.Number => value.GetRawText(),
        _ => value.GetRawText(),
    };
}
