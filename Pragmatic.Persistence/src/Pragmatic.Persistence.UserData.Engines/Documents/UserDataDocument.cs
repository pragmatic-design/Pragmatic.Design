using Pragmatic.Persistence.Documents.Attributes;
using Pragmatic.Persistence.Documents.Schema;

namespace Pragmatic.Persistence.UserData.Engines.Documents;

/// <summary>
///     A document of an <c>[EnableUserData]</c> boundary the documents engine serves (collection <c>__UserData</c>), read and written by
///     <see cref="DocUserDataStore" />. The fields are <see cref="Sql.UserDataRow" />'s columns.
/// </summary>
[Document("__UserData")]
public sealed partial class UserDataDocument : IUserDataFields
{
    /// <summary>The collection in a boundary's <c>{Boundary}DocSchema</c>: the index EF Core's configuration declares, with its name.</summary>
    public static readonly DocCollectionSchema Schema = new("__UserData", "/id",
    [
        new DocIndex("IX___UserData_TenantId_Kind_Target_OwnerId", ["TenantId", "Kind", "Target", "OwnerId"]),
    ], []);

    [Key]
    public Guid Id { get; set; }

    public string TenantId { get; set; } = "";

    public string OwnerId { get; set; } = "";

    public string Kind { get; set; } = "";

    public string Target { get; set; } = "";

    public string Name { get; set; } = "";

    public bool IsDefault { get; set; }

    public string SharedWithRole { get; set; } = "";

    public bool SharedWithTenant { get; set; }

    public string Payload { get; set; } = "";

    /// <summary>When it was saved, in UTC ticks: a BSON datetime keeps milliseconds only.</summary>
    public long CreatedAt { get; set; }

    /// <summary>When it last changed, in UTC ticks.</summary>
    public long UpdatedAt { get; set; }
}
