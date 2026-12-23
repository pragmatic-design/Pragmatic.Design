namespace Pragmatic.Persistence.Documents.Conversion;

/// <summary>
///     A key known only at runtime that names one field under a field of the document (a custom field's id under <c>CustomFields</c>, #1149), checked
///     before it reaches a query: MongoDB reads a <c>.</c> in a path as a step into another document and a leading <c>$</c> as an operator, and
///     Cosmos DB's ORDER BY writes the key inside a quoted name. A key with either, an empty one, a quote, a backslash or a control character is
///     refused, whatever let it into the data.
/// </summary>
public static class DocFieldNames
{
    /// <summary>The path of <paramref name="key" /> under <paramref name="parent" /> (<c>CustomFields.rating</c>); a key that is not one field is refused.</summary>
    public static string Child(string parent, string key) => parent + "." + Key(key);

    /// <summary><paramref name="key" /> as it is, when it names one field; refused otherwise.</summary>
    public static string Key(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length == 0 || key[0] == '$' || key.AsSpan().IndexOfAny(".\"\\") >= 0 || key.Any(char.IsControl))
            throw new ArgumentException($"'{key}' does not name one field of a document: a key has no '.', no quote or backslash, no control character, and does not start with '$'.", nameof(key));
        return key;
    }
}
