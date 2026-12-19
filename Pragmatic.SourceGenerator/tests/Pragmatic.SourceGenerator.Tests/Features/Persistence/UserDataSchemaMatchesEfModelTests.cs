using System.Collections.Immutable;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Pragmatic.Persistence.EFCore.UserData;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Transforms;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     The database of an <c>[EnableUserData]</c> boundary gets the <c>__UserData</c> table, as the context that maps it expects.
/// </summary>
/// <remarks>
///     The same dual source as the subject key table: the generated context applies <see cref="UserDataRecordConfiguration" /> while the
///     migration schema is built from metadata, so a column missing here is mapped and never created, and the store fails on its first read.
/// </remarks>
public class UserDataSchemaMatchesEfModelTests
{
    private const string TableName = UserDataRecordConfiguration.TableName;

    private static ImmutableArray<TableSchemaModel> UserDataTables(bool hasUserData = true) =>
        [.. SchemaMetadataTransform
            .Transform(Entity(), EfCoreProvider.PostgreSql, "App", "MyApp", hasUserData: hasUserData)
            .Tables.AsImmutableArray()
            .Where(t => t.TableName == TableName)];

    /// <summary>The EF model, built from the configuration alone: no provider needed to read names.</summary>
    private static Microsoft.EntityFrameworkCore.Metadata.IReadOnlyEntityType EfType()
    {
        var builder = new ModelBuilder();
        builder.ApplyConfiguration(new UserDataRecordConfiguration());

        return builder.Model.GetEntityTypes().First(e => e.GetTableName() == TableName);
    }

    [Fact]
    public void ADatabaseOfABoundaryThatEnablesUserData_HasTheTable()
        => UserDataTables().Select(t => t.TableName).Should().BeEquivalentTo([TableName]);

    [Fact]
    public void TheSchemaAndTheEfModel_DescribeTheSameColumns()
    {
        var schema = UserDataTables()[0].Columns.AsImmutableArray();
        var model = EfType().GetProperties().ToList();

        schema.Select(c => c.Name).Order(StringComparer.Ordinal).Should()
            .Equal(model.Select(p => p.Name).Order(StringComparer.Ordinal));
        schema.Where(c => c.IsPrimaryKey).Select(c => c.Name).Order(StringComparer.Ordinal).Should()
            .Equal(EfType().FindPrimaryKey()!.Properties.Select(p => p.Name).Order(StringComparer.Ordinal));
        schema.Where(c => c.IsNullable).Select(c => c.Name).Order(StringComparer.Ordinal).Should()
            .Equal(model.Where(p => p.IsNullable).Select(p => p.Name).Order(StringComparer.Ordinal));
    }

    /// <summary>A list reads by tenant, kind and target, then owner: the index the EF model declares is the one the schema creates.</summary>
    [Fact]
    public void TheListIndex_IsTheOneTheEfModelDeclares()
    {
        var declared = EfType().GetIndexes().Single();

        UserDataTables()[0].Indexes.AsImmutableArray().Should().ContainSingle(i =>
            i.Name == UserDataRecordConfiguration.ListIndex
            && i.Columns.AsImmutableArray().SequenceEqual(declared.Properties.Select(p => p.Name)));
    }

    /// <summary>The control: a database of no boundary that enables user data has no table.</summary>
    [Fact]
    public void WithoutABoundaryThatEnablesUserData_ThereIsNoTable()
        => UserDataTables(hasUserData: false).Should().BeEmpty();

    private static ImmutableArray<EntityMetadataModel> Entity() =>
        ImmutableArray.Create(new EntityMetadataModel
        {
            TypeName = "Property",
            FullTypeName = "MyApp.Catalog.Entities.Property",
            Namespace = "MyApp.Catalog.Entities",
            IdType = "System.Guid",
            Accessibility = "public",
            IsValid = true,
            IsFromReference = true,
            BoundaryName = "Catalog",
            BoundaryTypeFullName = "MyApp.Catalog.CatalogBoundary",
        });
}
