namespace Pragmatic.Persistence.Sql.Schema;

/// <summary>One piece of a statement's text in each dialect's form, as the generator wrote it; null where the piece is empty.</summary>
public sealed class SqlDialectTexts(string? sqlite, string? postgreSql, string? sqlServer, string? mySql, string? oracle)
{
    /// <summary>The text in <paramref name="dialect" />'s form.</summary>
    public string? For(SqlDialect dialect) => dialect switch
    {
        SqlDialect.Sqlite => sqlite,
        SqlDialect.PostgreSql => postgreSql,
        SqlDialect.MySql => mySql,
        SqlDialect.Oracle => oracle,
        _ => sqlServer,
    };
}
