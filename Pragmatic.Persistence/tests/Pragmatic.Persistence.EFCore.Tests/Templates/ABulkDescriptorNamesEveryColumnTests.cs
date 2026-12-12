using System.Collections.Immutable;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Templates;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Persistence.EFCore.Tests.Templates;

/// <summary>
///     The generated bulk descriptor names the columns the generator adds, not only those the entity declares.
/// </summary>
/// <remarks>
///     The shape only: that the columns reach the database, with their values, is the Showcase's
///     <c>ABulkWriteOfAGeneratedEntityTests</c>, and that a column the descriptor misses is refused is
///     <c>ADescriptorThatMissesAColumnIsRefusedTests</c>.
/// </remarks>
public class ABulkDescriptorNamesEveryColumnTests
{
    private const string Role = "global::Pragmatic.Persistence.EFCore.Bulk.BulkColumnRole.";

    [Fact]
    public void TheKey_IsNamed_ThoughNoPropertyDeclaresIt()
    {
        var source = Render(Model());

        source.Should().Contain($"(\"PersistenceId\", {Role}Key)");
        source.Should().Contain("\"PersistenceId\" => (object?)entity.PersistenceId");
    }

    [Fact]
    public void TheAuditAndSoftDeleteColumns_AreNamed_ThoughNoPropertyDeclaresThem()
    {
        var source = Render(Model() with { IsAuditable = true, IsSoftDelete = true });

        source.Should().Contain($"(\"CreatedAt\", {Role}InsertOnly)");
        source.Should().Contain($"(\"UpdatedBy\", {Role}UpdateOnly)");
        source.Should().Contain($"(\"IsDeleted\", {Role}SoftDelete)");
    }

    [Fact]
    public void TheForeignKeyARelationGenerates_IsNamed()
    {
        var source = Render(Model() with
        {
            Navigations = ImmutableArray.Create(new NavigationMetadataModel
            {
                Name = "Customer", TargetTypeName = "Customer", NavigationType = "ManyToOne", ForeignKeyProperty = "CustomerId",
            }),
            GeneratedRelationProperties = ImmutableArray.Create(new GeneratedRelationPropertyModel
            {
                Kind = RelationPropertyKind.ForeignKey, Name = "CustomerId", TypeName = "System.Guid", FullTypeName = "System.Guid",
            }),
        });

        source.Should().Contain($"(\"CustomerId\", {Role}Regular)");
    }

    [Fact]
    public void AShadowForeignKey_IsNotNamed_ForTheExecutorToRefuse()
    {
        // No member to read it from: the executor sees the column missing and refuses the table.
        var source = Render(Model() with
        {
            Navigations = ImmutableArray.Create(new NavigationMetadataModel
            {
                Name = "Customer", TargetTypeName = "Customer", NavigationType = "ManyToOne", ForeignKeyProperty = "CustomerId",
            }),
        });

        source.Should().NotContain("\"CustomerId\"");
    }

    [Fact]
    public void AValueObject_IsNamedOneColumnPerMember()
    {
        var source = Render(Model() with
        {
            Properties = ImmutableArray.Create(new PropertyMetadataModel
            {
                Name = "Support",
                TypeName = "MyApp.ContactInfo",
                ValueObjectColumns = ImmutableArray.Create(
                    new ValueObjectColumnModel { ColumnName = "Support_Email", TypeName = "System.String", MemberName = "Email" },
                    new ValueObjectColumnModel { ColumnName = "Support_Phone", TypeName = "System.String", MemberName = "Phone" }),
            }),
        });

        source.Should().Contain($"(\"Support.Email\", {Role}Regular)");
        source.Should().Contain("\"Support.Phone\" => (object?)entity.Support.Phone");
        source.Should().NotContain("\"Support\" =>");
    }

    [Fact]
    public void OnPostgreSql_TheRowVersion_IsNotNamed()
    {
        // It is xmin there, a system column the database writes; anywhere else the save advances it, so it is Computed.
        var model = Model() with
        {
            IsConcurrencyAware = true,
            Properties = ImmutableArray.Create(new PropertyMetadataModel { Name = "RowVersion", TypeName = "ulong" }),
        };

        Render(model, EfCoreProvider.PostgreSql).Should().NotContain("\"RowVersion\"");
        Render(model, EfCoreProvider.SqlServer).Should().Contain($"(\"RowVersion\", {Role}Computed)");
    }

    [Fact]
    public void ATenantRow_TakesTheTenantBeforeTheBulkWrite()
    {
        var source = Render(Model() with { IsTenantEntity = true });

        source.Should().Contain("((global::Pragmatic.MultiTenancy.ITenantEntity)__entity).TenantId = __tenantId;");
        source.Should().Contain("((global::Pragmatic.MultiTenancy.ITenantEntity)entity).TenantId = __tenantId;");
        Render(Model()).Should().NotContain("__tenantId", "the control: an entity without a tenant has nothing to take");
    }

    private static string Render(EntityMetadataModel model, EfCoreProvider provider = EfCoreProvider.Generic)
        => new RepositoryTemplate(model, provider).RenderOutput().Text;

    private static EntityMetadataModel Model() => new()
    {
        TypeName = "Order",
        FullTypeName = "MyApp.Sales.Entities.Order",
        Namespace = "MyApp.Sales.Entities",
        IdType = "System.Guid",
        BoundaryName = "Sales",
        Properties = ImmutableArray.Create(new PropertyMetadataModel { Name = "OrderNumber", TypeName = "string" }),
    };
}
