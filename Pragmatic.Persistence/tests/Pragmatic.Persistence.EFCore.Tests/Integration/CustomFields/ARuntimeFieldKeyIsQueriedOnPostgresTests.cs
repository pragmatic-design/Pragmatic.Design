using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Xunit;

namespace Pragmatic.Persistence.EFCore.Tests.Integration.CustomFields;

/// <summary><see cref="ARuntimeFieldKeyIsQueriedInTheDatabase" /> on PostgreSQL, a <c>jsonb</c> column.</summary>
[Trait("Category", "Testcontainers")]
public sealed class ARuntimeFieldKeyIsQueriedOnPostgresTests(PostgresContainerFixture fixture)
    : ARuntimeFieldKeyIsQueriedInTheDatabase, IClassFixture<PostgresContainerFixture>
{
    protected override bool NullsSortFirst => false;

    protected override bool FindsAnEscapedKey => true;

    protected override FieldedContext CreateContext()
    {
        var connection = new global::Npgsql.NpgsqlConnectionStringBuilder(fixture.ConnectionString)
        {
            Database = "fields_" + Guid.NewGuid().ToString("N"),
        };

        return new FieldedContext(new DbContextOptionsBuilder<FieldedContext>()
            .UseNpgsql(connection.ConnectionString)
            .ReplaceService<IModelCacheKeyFactory, FieldedModelCacheKeyFactory>()
            .Options, FieldedProvider.PostgreSql);
    }
}
