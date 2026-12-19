using Pragmatic.Persistence.Sql.Attributes;

namespace Pragmatic.Persistence.UserData.Engines.Sql;

/// <summary>
///     A document of an <c>[EnableUserData]</c> boundary the Sql engine serves (<c>__UserData</c>), read and written by
///     <see cref="SqlUserDataStore" />. The table is EF Core's (<c>UserDataRecordConfiguration</c>), column for column, so a database holds one
///     <c>__UserData</c> whichever engine writes it.
/// </summary>
[Entity]
[Table("__UserData")]
public sealed class UserDataRow : IUserDataFields
{
    [Key]
    public Guid Id { get; set; }

    [MaxLength(UserDataRecord.MaxKeyLength)]
    public string TenantId { get; set; } = "";

    [MaxLength(UserDataRecord.MaxKeyLength)]
    public string OwnerId { get; set; } = "";

    [MaxLength(UserDataRecord.MaxKeyLength)]
    public string Kind { get; set; } = "";

    [MaxLength(UserDataRecord.MaxKeyLength)]
    public string Target { get; set; } = "";

    [MaxLength(UserDataRecord.MaxNameLength)]
    public string Name { get; set; } = "";

    public bool IsDefault { get; set; }

    [MaxLength(UserDataRecord.MaxKeyLength)]
    public string SharedWithRole { get; set; } = "";

    public bool SharedWithTenant { get; set; }

    /// <summary>The payload; unbounded, as the configuration's column.</summary>
    public string Payload { get; set; } = "";

    /// <summary>When it was saved, in UTC ticks.</summary>
    public long CreatedAt { get; set; }

    /// <summary>When it last changed, in UTC ticks.</summary>
    public long UpdatedAt { get; set; }
}
