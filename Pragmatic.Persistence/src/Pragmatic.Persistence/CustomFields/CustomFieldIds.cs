namespace Pragmatic.Persistence.CustomFields;

/// <summary>
///     The alphabet of a field id: an ASCII letter first, then ASCII letters, digits, <c>_</c> and <c>-</c>, at most 64 characters.
/// </summary>
/// <remarks>
///     The id is a key of a JSON column, read by each database's JSON functions. A quote in it is written escaped by a JSON encoder, and SQL
///     Server's JSON path does not match the escaped form while PostgreSQL and SQLite do (measured: <c>ARuntimeFieldKeyIsQueriedInTheDatabase</c>).
///     Restricting the id makes every provider read every key, whoever wrote the column. The label carries the text a user reads.
/// </remarks>
public static class CustomFieldIds
{
    /// <summary>The longest id.</summary>
    public const int MaxLength = 64;

    /// <summary>Whether <paramref name="id" /> may name a field.</summary>
    public static bool IsValid(string? id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > MaxLength || !char.IsAsciiLetter(id[0]))
            return false;
        foreach (var c in id)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c != '_' && c != '-')
                return false;
        }

        return true;
    }
}
