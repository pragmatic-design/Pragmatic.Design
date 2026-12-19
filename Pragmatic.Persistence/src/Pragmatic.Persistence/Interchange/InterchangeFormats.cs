namespace Pragmatic.Persistence.Interchange;

/// <summary>The formats of an export or an import by name, by file and by media type, as a generated export and import read them.</summary>
public static class InterchangeFormats
{
    /// <summary>The format <paramref name="name" /> names (<c>json</c>, <c>csv</c>, <c>xlsx</c>, any case); <see cref="InterchangeFormat.None" /> for any other.</summary>
    public static InterchangeFormat Parse(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        "json" => InterchangeFormat.Json,
        "csv" => InterchangeFormat.Csv,
        "xlsx" => InterchangeFormat.Xlsx,
        _ => InterchangeFormat.None,
    };

    /// <summary>The format of a file by its extension; <see cref="InterchangeFormat.None" /> when it has none of the three.</summary>
    public static InterchangeFormat OfFile(string? fileName)
        => fileName is null ? InterchangeFormat.None : Parse(Path.GetExtension(fileName).TrimStart('.'));

    /// <summary>The media type a file of <paramref name="format" /> is served with.</summary>
    public static string ContentType(InterchangeFormat format) => format switch
    {
        InterchangeFormat.Csv => "text/csv",
        InterchangeFormat.Xlsx => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        _ => "application/json",
    };

    /// <summary>The extension of a file of <paramref name="format" />, without its dot.</summary>
    public static string Extension(InterchangeFormat format) => format switch
    {
        InterchangeFormat.Csv => "csv",
        InterchangeFormat.Xlsx => "xlsx",
        _ => "json",
    };

    /// <summary>Whether <paramref name="offered" /> holds exactly one format, <paramref name="format" />.</summary>
    public static bool Offers(InterchangeFormat offered, InterchangeFormat format)
        => format is InterchangeFormat.Json or InterchangeFormat.Csv or InterchangeFormat.Xlsx && (offered & format) == format;
}
