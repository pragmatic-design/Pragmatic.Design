
namespace Showcase.Host;

/// <summary>
/// Operational database — owns Booking and Catalog boundaries.
/// Booking reads Catalog entities (Property, RoomType) via SQL join,
/// which is valid because both boundaries share this database.
/// Reads go to <c>ConnectionStrings:App:Read</c> when it has a value (a replica, or the primary under a read-only account), and to the
/// primary when it has none, which is how the Showcase runs by default.
/// </summary>
[PragmaticDatabase(Provider = DatabaseProvider.PostgreSql, ConfigKey = "ConnectionStrings:App", ReadConfigKey = "ConnectionStrings:App:Read")]
public sealed class ShowcaseAppDatabase : PragmaticDatabase;
