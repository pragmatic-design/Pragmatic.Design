namespace Pragmatic.Persistence.Connections;

/// <summary>
///     What a connection is opened for, and so which of a database's connections it is: the primary, or the one a database declares for
///     reading (<c>[PragmaticDatabase(ReadConfigKey = …)]</c>, a replica or the primary under a read-only account).
/// </summary>
/// <remarks>
///     A purpose chooses a connection, and with it the database account; it never changes what the caller sees. The filters are the caller's on
///     every connection.
/// </remarks>
public enum ConnectionPurpose
{
    /// <summary>The primary: every write, every read inside a write, and every read nothing asked to route elsewhere.</summary>
    Write = 0,

    /// <summary>The database's read connection, when it declares one; the primary when it does not.</summary>
    Read = 1,
}
