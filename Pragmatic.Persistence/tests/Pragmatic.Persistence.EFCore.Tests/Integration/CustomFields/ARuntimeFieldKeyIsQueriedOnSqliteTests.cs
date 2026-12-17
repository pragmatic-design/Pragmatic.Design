using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Pragmatic.Persistence.EFCore.Tests.Integration.CustomFields;

/// <summary><see cref="ARuntimeFieldKeyIsQueriedInTheDatabase" /> on SQLite, a <c>TEXT</c> column read with <c>json_extract</c>.</summary>
public sealed class ARuntimeFieldKeyIsQueriedOnSqliteTests : ARuntimeFieldKeyIsQueriedInTheDatabase, IDisposable
{
    // One in-memory database per test, kept alive by its open connection.
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public ARuntimeFieldKeyIsQueriedOnSqliteTests() => _connection.Open();

    protected override bool NullsSortFirst => true;

    protected override bool FindsAnEscapedKey => true;

    protected override FieldedContext CreateContext()
        => new(new DbContextOptionsBuilder<FieldedContext>()
            .UseSqlite(_connection)
            .ReplaceService<IModelCacheKeyFactory, FieldedModelCacheKeyFactory>()
            .Options, FieldedProvider.Sqlite);

    public void Dispose() => _connection.Dispose();
}
