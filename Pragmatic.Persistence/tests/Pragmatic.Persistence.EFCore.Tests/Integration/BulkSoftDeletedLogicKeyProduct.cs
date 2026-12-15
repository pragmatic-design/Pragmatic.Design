using Pragmatic.Persistence.EFCore.Bulk;

namespace Pragmatic.Persistence.EFCore.Tests.Integration;

/// <summary>
///     A logic key unique per tenant on a soft-delete entity, as the generated context writes it for <c>[LogicKey]</c> with
///     <c>[SoftDelete]</c> on a tenant entity: the index is <c>(TenantId, Sku)</c> and leaves the deleted rows out (<c>HasFilter</c>).
/// </summary>
/// <remarks>
///     An upsert by the logic key has to name that index: its columns, the tenant's included, and its predicate. PostgreSQL and SQLite infer
///     an index only from a conflict target that matches it, and refuse the statement otherwise; SQL Server's MERGE matches whatever its
///     condition says (#1169).
/// </remarks>
internal class BulkSoftDeletedLogicKeyProduct
{
    public Guid PersistenceId { get; set; }
    public string TenantId { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsDeleted { get; set; }

    public static readonly BulkEntityDescriptor<BulkSoftDeletedLogicKeyProduct> Descriptor = new()
    {
        Columns =
        [
            ("PersistenceId", BulkColumnRole.Key),
            ("TenantId", BulkColumnRole.Regular),
            ("Sku", BulkColumnRole.LogicKey),
            ("Name", BulkColumnRole.Regular),
            ("IsDeleted", BulkColumnRole.SoftDelete)
        ],
        ReadValue = static (entity, prop) => prop switch
        {
            "PersistenceId" => entity.PersistenceId,
            "TenantId" => entity.TenantId,
            "Sku" => entity.Sku,
            "Name" => entity.Name,
            "IsDeleted" => entity.IsDeleted,
            _ => null
        }
    };
}
