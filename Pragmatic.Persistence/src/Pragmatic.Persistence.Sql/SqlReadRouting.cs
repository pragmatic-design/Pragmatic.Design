using Pragmatic.Persistence.Connections;

namespace Pragmatic.Persistence.Sql;

/// <summary>
///     The application's route for a session's reads (#1146): set <see cref="SqlSession.ReadsOnReadConnection" /> to
///     <see cref="ReadsOnReadConnection" /> beside <see cref="SqlSession.ReadConnection" />, and a query reads the read connection when the
///     operation around it is a read (a <c>[Query]</c>, a read endpoint), the primary when it writes or asked for the primary.
/// </summary>
/// <example>
///     <code>
///     new SqlSession(primary.OpenConnection(), SqlDialect.PostgreSql)
///     {
///         ReadConnection = () => replica.OpenConnection(),
///         ReadsOnReadConnection = SqlReadRouting.ReadsOnReadConnection,
///     };
///     </code>
/// </example>
public static class SqlReadRouting
{
    /// <summary>True while the ambient route (<see cref="ConnectionRouting.Purpose" />) is a read.</summary>
    public static Func<bool> ReadsOnReadConnection { get; } = static () => ConnectionRouting.Purpose == ConnectionPurpose.Read;
}
