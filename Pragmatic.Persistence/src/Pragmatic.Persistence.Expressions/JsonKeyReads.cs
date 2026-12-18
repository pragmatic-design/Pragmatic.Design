using System.Text.Json;

namespace Pragmatic.Persistence.Expressions;

/// <summary>
///     The reads a query makes of a key known only at runtime in a column holding a JSON object (a <c>[HasCustomFields]</c> entity's values,
///     #1135): as text, as a number, as a boolean. Each engine translates them into its database's JSON read; outside a query they read the
///     object in memory. A row without the key reads null.
/// </summary>
/// <remarks>
///     <para>
///         The key and its JSON path travel as parameters, never as statement text. The path is what SQL Server and SQLite need to find the
///         key; PostgreSQL and the Sql engine take the key itself. <see cref="PathOf" /> builds it, so a quote in a key stays part of the name.
///     </para>
///     <para>
///         Here, in a library every engine references, because the Sql engine's translator recognises the calls by their method and has to be
///         able to name it.
///     </para>
/// </remarks>
public static class JsonKeyReads
{
    /// <summary>The JSON path of <paramref name="key" />: <c>$."key"</c>, with a backslash and a quote escaped.</summary>
    public static string PathOf(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return "$.\"" + key.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
    }

    /// <summary>The value at <paramref name="key" /> as text: a string as it is; null when the object has no such key or holds something else.</summary>
    public static string? Text(IReadOnlyDictionary<string, JsonElement>? json, string key, string path)
        => Read(json, key) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    /// <summary>The value at <paramref name="key" /> as a number; null when the object has no such key or holds something else.</summary>
    public static double? Number(IReadOnlyDictionary<string, JsonElement>? json, string key, string path)
        => Read(json, key) is { ValueKind: JsonValueKind.Number } value ? value.GetDouble() : null;

    /// <summary>The value at <paramref name="key" /> as a boolean; null when the object has no such key or holds something else.</summary>
    public static bool? Boolean(IReadOnlyDictionary<string, JsonElement>? json, string key, string path)
        => Read(json, key) is { ValueKind: JsonValueKind.True or JsonValueKind.False } value ? value.GetBoolean() : null;

    private static JsonElement? Read(IReadOnlyDictionary<string, JsonElement>? json, string key)
        => json is not null && json.TryGetValue(key, out var value) ? value : null;
}
