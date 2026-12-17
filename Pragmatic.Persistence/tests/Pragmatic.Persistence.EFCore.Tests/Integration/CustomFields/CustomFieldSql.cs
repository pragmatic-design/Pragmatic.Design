namespace Pragmatic.Persistence.EFCore.Tests.Integration.CustomFields;

/// <summary>
///     The two reads a custom field needs in a query, as database functions: its value as text and as a number. Each provider translates
///     them in <see cref="FieldedContext" />; called outside a query they throw.
/// </summary>
/// <remarks>
///     The locator is what the provider's function takes to find the key: the key itself on PostgreSQL
///     (<c>jsonb_extract_path_text</c>), a JSON path on SQL Server and SQLite (<c>JSON_VALUE</c>, <c>json_extract</c>), built in C# by
///     <see cref="FieldedContext.Locate" />. Either way it reaches the database as a parameter, never as SQL text.
/// </remarks>
public static class CustomFieldSql
{
    public static string? Text(string? json, string locator) => throw new InvalidOperationException("Translated by the database only.");

    public static double? Number(string? json, string locator) => throw new InvalidOperationException("Translated by the database only.");
}
