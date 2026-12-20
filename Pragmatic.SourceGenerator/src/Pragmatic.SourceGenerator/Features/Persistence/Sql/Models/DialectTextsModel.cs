namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Models;

/// <summary>One piece of statement text in each dialect's form (<c>SqlDialectTexts</c>); null where the piece is empty.</summary>
internal sealed record DialectTextsModel(string? Sqlite, string? PostgreSql, string? SqlServer, string? MySql, string? Oracle);
