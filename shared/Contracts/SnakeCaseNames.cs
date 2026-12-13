// Linked into Pragmatic.Persistence.EFCore (net10.0) and Pragmatic.SourceGenerator (netstandard2.0).
// One rule, every reader: see the remarks below before adding a copy anywhere.

// ReSharper disable once CheckNamespace
namespace Pragmatic.Contracts;

/// <summary>
///     The snake_case form of a table or column name derived from a C# identifier (<c>OrderLines</c> → <c>order_lines</c>,
///     <c>CustomerId</c> → <c>customer_id</c>), for a solution that sets <c>PragmaticNamingConvention</c> to <c>SnakeCase</c>.
/// </summary>
/// <remarks>
///     <para>
///         ⚠️ One rule for every consumer of the schema: the migration schema, EF Core's model, the Sql engine and the documents engine
///         each write the names they read, and two spellings of a name are a table one of them creates and another never finds. A
///         linked file is the shape where the copies cannot drift, because there is one.
///     </para>
///     <para>
///         A word starts at an upper-case letter that follows a lower-case letter or a digit (<c>CustomerId</c>), and at the last
///         letter of an acronym followed by a lower-case one (<c>HTTPRequests</c> → <c>http_requests</c>). A digit stays with the
///         word before it (<c>Address2Line</c> → <c>address2_line</c>), and an underscore already there is kept, not doubled.
///     </para>
///     <para>Internal on purpose, as <c>SensitiveGridFieldNames</c> is: two assemblies some test projects reference together.</para>
/// </remarks>
internal static class SnakeCaseNames
{
    /// <summary>The snake_case form of <paramref name="name" />.</summary>
    public static string Of(string name)
    {
        if (string.IsNullOrEmpty(name))
            return name;

        var builder = new System.Text.StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c) && i > 0 && name[i - 1] != '_')
            {
                var previous = name[i - 1];
                var nextIsLower = i + 1 < name.Length && char.IsLower(name[i + 1]);
                if (char.IsLower(previous) || char.IsDigit(previous) || (char.IsUpper(previous) && nextIsLower))
                    builder.Append('_');
            }

            builder.Append(char.ToLowerInvariant(c));
        }

        return builder.ToString();
    }

    /// <summary>
    ///     <paramref name="sql" /> with each quoted identifier that <paramref name="renamed" /> has an entry for replaced by its new name:
    ///     an index filter or a check constraint names its columns, so a column renamed has to be renamed there too.
    /// </summary>
    /// <remarks>
    ///     Both quotings a fragment is written in: <c>"Name"</c> (ANSI, the form the generator writes) and <c>[Name]</c> (T-SQL, the form
    ///     the SQL Server schema rewrites it to). An identifier with no entry, and every character outside a quoted identifier, is left
    ///     as it is: a string literal in single quotes is not an identifier.
    /// </remarks>
    public static string RenameQuoted(string sql, System.Collections.Generic.IReadOnlyDictionary<string, string> renamed)
    {
        if (string.IsNullOrEmpty(sql) || renamed.Count == 0)
            return sql;

        var builder = new System.Text.StringBuilder(sql.Length + 16);
        var i = 0;
        while (i < sql.Length)
        {
            var c = sql[i];
            if (c == '\'')
            {
                var end = sql.IndexOf('\'', i + 1);
                end = end < 0 ? sql.Length - 1 : end;
                builder.Append(sql, i, end - i + 1);
                i = end + 1;
                continue;
            }

            var close = c switch { '"' => '"', '[' => ']', _ => '\0' };
            if (close != '\0')
            {
                var end = sql.IndexOf(close, i + 1);
                if (end > i)
                {
                    var name = sql.Substring(i + 1, end - i - 1);
                    builder.Append(c).Append(renamed.TryGetValue(name, out var to) ? to : name).Append(close);
                    i = end + 1;
                    continue;
                }
            }

            builder.Append(c);
            i++;
        }

        return builder.ToString();
    }
}
