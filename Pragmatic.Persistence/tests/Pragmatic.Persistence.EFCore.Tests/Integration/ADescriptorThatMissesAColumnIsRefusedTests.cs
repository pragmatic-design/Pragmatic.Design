using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Pragmatic.Persistence.EFCore.Bulk;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Persistence.EFCore.Tests.Integration;

/// <summary>
///     A bulk descriptor is held to the table EF Core maps: one that leaves a column out, or names a property the model does not
///     map, is refused before anything is written.
/// </summary>
/// <remarks>
///     The generated descriptor used to leave out the key and every column a trait or a relation adds, and an insert wrote rows
///     without them. These tests write their descriptors by hand, which is how the hand-written descriptors of the executor's other
///     tests never saw it: now every descriptor, written or generated, meets the model before the first row. Each test has an entity
///     type of its own, because the executor caches what it resolves per context and entity type.
/// </remarks>
public sealed class ADescriptorThatMissesAColumnIsRefusedTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly RefusalContext _db;

    public ADescriptorThatMissesAColumnIsRefusedTests()
    {
        _connection.Open();
        _db = new RefusalContext(new DbContextOptionsBuilder<RefusalContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task ADescriptorWithoutAMappedColumn_IsRefused_AndWritesNothing()
    {
        var descriptor = new BulkEntityDescriptor<Shelf>
        {
            Columns = [("PersistenceId", BulkColumnRole.Key), ("Label", BulkColumnRole.Regular)],
            ReadValue = static (entity, prop) => prop switch
            {
                "PersistenceId" => entity.PersistenceId,
                "Label" => entity.Label,
                _ => null,
            },
        };

        var write = () => BulkExecutor.InsertAsync(
            _db, [new Shelf { PersistenceId = Guid.NewGuid(), Label = "A", AisleId = Guid.NewGuid() }], descriptor, null, null, null,
            CancellationToken.None);

        (await write.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("AisleId");
        (await _db.Shelves.CountAsync()).Should().Be(0, "the refusal comes before the first row");
    }

    [Fact]
    public async Task ADescriptorThatCoversEveryColumn_Writes()
    {
        var descriptor = new BulkEntityDescriptor<Bin>
        {
            Columns = [("PersistenceId", BulkColumnRole.Key), ("Label", BulkColumnRole.Regular)],
            ReadValue = static (entity, prop) => prop switch
            {
                "PersistenceId" => entity.PersistenceId,
                "Label" => entity.Label,
                _ => null,
            },
        };

        var written = await BulkExecutor.InsertAsync(
            _db, [new Bin { PersistenceId = Guid.NewGuid(), Label = "B" }], descriptor, null, null, null, CancellationToken.None);

        written.Should().Be(1, "the control: the same shape, every column named");
    }

    [Fact]
    public async Task ADescriptorNamingAPropertyTheModelDoesNotMap_IsRefused()
    {
        var descriptor = new BulkEntityDescriptor<Crate>
        {
            Columns = [("PersistenceId", BulkColumnRole.Key), ("Label", BulkColumnRole.Regular), ("Weight", BulkColumnRole.Regular)],
            ReadValue = static (entity, prop) => prop switch
            {
                "PersistenceId" => entity.PersistenceId,
                "Label" => entity.Label,
                _ => null,
            },
        };

        var write = () => BulkExecutor.InsertAsync(
            _db, [new Crate { PersistenceId = Guid.NewGuid(), Label = "C" }], descriptor, null, null, null, CancellationToken.None);

        (await write.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("Weight");
    }

    private sealed class Shelf
    {
        public Guid PersistenceId { get; set; }
        public string Label { get; set; } = "";
        public Guid AisleId { get; set; }
    }

    private sealed class Bin
    {
        public Guid PersistenceId { get; set; }
        public string Label { get; set; } = "";
    }

    private sealed class Crate
    {
        public Guid PersistenceId { get; set; }
        public string Label { get; set; } = "";
    }

    private sealed class RefusalContext(DbContextOptions<RefusalContext> options) : DbContext(options)
    {
        public DbSet<Shelf> Shelves => Set<Shelf>();
        public DbSet<Bin> Bins => Set<Bin>();
        public DbSet<Crate> Crates => Set<Crate>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Shelf>().HasKey(e => e.PersistenceId);
            modelBuilder.Entity<Bin>().HasKey(e => e.PersistenceId);
            modelBuilder.Entity<Crate>().HasKey(e => e.PersistenceId);
        }
    }
}
