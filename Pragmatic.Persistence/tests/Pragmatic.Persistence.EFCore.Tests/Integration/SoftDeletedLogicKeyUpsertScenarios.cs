using Microsoft.EntityFrameworkCore;
using Pragmatic.Persistence.EFCore.Bulk;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Persistence.EFCore.Tests.Integration;

/// <summary>
///     An upsert by the logic key on an entity whose unique index is per tenant and leaves the soft-deleted rows out (#1169), run by each
///     provider's suite.
/// </summary>
/// <remarks>
///     The statement has to match the rows that index tells apart: by tenant and key, among the live ones. Matching on the key alone,
///     PostgreSQL and SQLite refused the conflict target (no index to infer from), and SQL Server's MERGE matched a deleted row, or another
///     tenant's, and wrote into it.
/// </remarks>
internal static class SoftDeletedLogicKeyUpsertScenarios
{
    private const string Tenant = "tenant-a";
    private const string OtherTenant = "tenant-b";

    /// <summary>A live row with the key is updated, through the single upsert and the batched one, and keeps its primary key.</summary>
    public static async Task ALiveRowIsUpdatedByItsKey(BulkTestDbContext db)
    {
        var id = Guid.NewGuid();
        db.SoftDeletedLogicKeyProducts.Add(Product(id, Tenant, "Before"));
        await db.SaveChangesAsync().ConfigureAwait(false);
        db.ChangeTracker.Clear();

        await BulkExecutor.UpsertSingleAsync(
            db, Product(Guid.NewGuid(), Tenant, "Single"),
            BulkSoftDeletedLogicKeyProduct.Descriptor, null, null, UpsertMatch.LogicKey, CancellationToken.None).ConfigureAwait(false);

        (await RowsAsync(db).ConfigureAwait(false)).Should().ContainSingle()
            .Which.Should().Match<BulkSoftDeletedLogicKeyProduct>(p => p.PersistenceId == id && p.Name == "Single");

        await BulkExecutor.UpsertAsync(
            db, [Product(Guid.NewGuid(), Tenant, "Batched")],
            BulkSoftDeletedLogicKeyProduct.Descriptor, null, null, new UpsertOptions { MatchOn = UpsertMatch.LogicKey },
            CancellationToken.None).ConfigureAwait(false);

        (await RowsAsync(db).ConfigureAwait(false)).Should().ContainSingle()
            .Which.Should().Match<BulkSoftDeletedLogicKeyProduct>(p => p.PersistenceId == id && p.Name == "Batched");
    }

    /// <summary>The control: a deleted row with the key is not matched; a new live row is inserted and the deleted one is left as it was.</summary>
    public static async Task ADeletedRowIsNotMatched(BulkTestDbContext db)
    {
        var deleted = Guid.NewGuid();
        var row = Product(deleted, Tenant, "Deleted");
        row.IsDeleted = true;
        db.SoftDeletedLogicKeyProducts.Add(row);
        await db.SaveChangesAsync().ConfigureAwait(false);
        db.ChangeTracker.Clear();

        var inserted = Guid.NewGuid();
        await BulkExecutor.UpsertSingleAsync(
            db, Product(inserted, Tenant, "Live"),
            BulkSoftDeletedLogicKeyProduct.Descriptor, null, null, UpsertMatch.LogicKey, CancellationToken.None).ConfigureAwait(false);

        var rows = await RowsAsync(db).ConfigureAwait(false);
        rows.Should().HaveCount(2);
        rows.Single(p => p.PersistenceId == deleted).Should()
            .Match<BulkSoftDeletedLogicKeyProduct>(p => p.IsDeleted && p.Name == "Deleted", "the deleted row is not the one the key names");
        rows.Single(p => p.PersistenceId == inserted).Should()
            .Match<BulkSoftDeletedLogicKeyProduct>(p => !p.IsDeleted && p.Name == "Live");
    }

    /// <summary>The other control: the same key in another tenant is another row, inserted beside it, and that tenant's row is left alone.</summary>
    public static async Task AnotherTenantsRowIsNotMatched(BulkTestDbContext db)
    {
        var theirs = Guid.NewGuid();
        db.SoftDeletedLogicKeyProducts.Add(Product(theirs, OtherTenant, "Theirs"));
        await db.SaveChangesAsync().ConfigureAwait(false);
        db.ChangeTracker.Clear();

        var ours = Guid.NewGuid();
        await BulkExecutor.UpsertSingleAsync(
            db, Product(ours, Tenant, "Ours"),
            BulkSoftDeletedLogicKeyProduct.Descriptor, null, null, UpsertMatch.LogicKey, CancellationToken.None).ConfigureAwait(false);

        var rows = await RowsAsync(db).ConfigureAwait(false);
        rows.Should().HaveCount(2);
        rows.Single(p => p.PersistenceId == theirs).Should()
            .Match<BulkSoftDeletedLogicKeyProduct>(p => p.TenantId == OtherTenant && p.Name == "Theirs", "another tenant's row is not ours to write");
        rows.Single(p => p.PersistenceId == ours).Should()
            .Match<BulkSoftDeletedLogicKeyProduct>(p => p.TenantId == Tenant && p.Name == "Ours");
    }

    private static BulkSoftDeletedLogicKeyProduct Product(Guid id, string tenant, string name)
        => new() { PersistenceId = id, TenantId = tenant, Sku = "SKU-1", Name = name };

    private static async Task<List<BulkSoftDeletedLogicKeyProduct>> RowsAsync(BulkTestDbContext db)
    {
        db.ChangeTracker.Clear();
        return await db.SoftDeletedLogicKeyProducts.AsNoTracking().ToListAsync().ConfigureAwait(false);
    }
}
