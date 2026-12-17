using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Xunit;

namespace Pragmatic.Persistence.EFCore.Tests.Integration.CustomFields;

/// <summary><see cref="ARuntimeFieldKeyIsQueriedInTheDatabase" /> on SQL Server, an <c>nvarchar(max)</c> column read with <c>JSON_VALUE</c>.</summary>
[Trait("Category", "Testcontainers")]
public sealed class ARuntimeFieldKeyIsQueriedOnSqlServerTests(SqlServerContainerFixture fixture)
    : ARuntimeFieldKeyIsQueriedInTheDatabase, IClassFixture<SqlServerContainerFixture>
{
    protected override bool NullsSortFirst => true;

    protected override bool FindsAnEscapedKey => false;

    protected override FieldedContext CreateContext()
    {
        var connection = new SqlConnectionStringBuilder(fixture.ConnectionString)
        {
            InitialCatalog = "fields_" + Guid.NewGuid().ToString("N"),
        };

        return new FieldedContext(new DbContextOptionsBuilder<FieldedContext>()
            .UseSqlServer(connection.ConnectionString)
            .ReplaceService<IModelCacheKeyFactory, FieldedModelCacheKeyFactory>()
            .Options, FieldedProvider.SqlServer);
    }
}
