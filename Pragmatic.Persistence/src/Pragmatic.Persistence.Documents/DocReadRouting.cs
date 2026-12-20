using Pragmatic.Persistence.Connections;

namespace Pragmatic.Persistence.Documents;

/// <summary>
///     The application's route for a session's reads (#1146): set <see cref="DocSession.ReadsOnReadConnection" /> to
///     <see cref="ReadsOnReadConnection" /> beside <see cref="DocSession.ReadClient" />, and a query reads through the read client when the
///     operation around it is a read (a <c>[Query]</c>, a read endpoint), through the primary when it writes or asked for the primary.
/// </summary>
/// <example>
///     <code>
///     new DocSession(primary, "app")
///     {
///         ReadClient = secondary,
///         ReadsOnReadConnection = DocReadRouting.ReadsOnReadConnection,
///     };
///     </code>
/// </example>
public static class DocReadRouting
{
    /// <summary>True while the ambient route (<see cref="ConnectionRouting.Purpose" />) is a read.</summary>
    public static Func<bool> ReadsOnReadConnection { get; } = static () => ConnectionRouting.Purpose == ConnectionPurpose.Read;
}
