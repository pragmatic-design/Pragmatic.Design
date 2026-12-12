using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Testing.Assertions;
using Showcase.IntegrationTests.Infrastructure;

namespace Showcase.IntegrationTests.EntityPersistence;

/// <summary>
///     Every table EF Core's model of a boundary queries is a table of the schema the migrator creates.
/// </summary>
/// <remarks>
///     <para>
///         The two read the table's name from different places, and for an entity carrying <c>[Table]</c> they disagreed: the schema
///         honoured the attribute, the EF Core configuration pluralised the type's name. The build was clean, the host started, and
///         every read of the entity answered 42P01. <c>Fee</c> carries <c>[Table("fee_ledger")]</c> so this suite has such an entity, and
///         <c>InheritanceTests</c> reads it through its repository.
///     </para>
///     <para>
///         Read from the model and the generated schema rather than from the database, so a later change that splits the two again
///         fails here by naming the entity, not at the first query of whichever test happens to touch it.
///     </para>
/// </remarks>
public class EveryTableEfCoreQueriesIsInTheSchemaTests(PostgresFixture fixture) : IntegrationTestBase(fixture)
{
    private static readonly Type[] Boundaries =
    [
        typeof(Showcase.Accounts.AccountsBoundary), typeof(Showcase.Billing.BillingBoundary),
        typeof(Showcase.Booking.BookingBoundary), typeof(Showcase.Catalog.CatalogBoundary),
    ];

    [Fact]
    public void EveryTableTheModelQueries_IsATableOfTheSchema()
    {
        var schema = Showcase.ShowcaseAppDatabaseSchema.Current.Tables.Concat(Showcase.ShowcaseFinancialDatabaseSchema.Current.Tables)
            .Select(t => $"{t.SchemaName}.{t.Name}")
            .ToHashSet(StringComparer.Ordinal);

        using var scope = Services.CreateScope();
        var queried = Boundaries
            .SelectMany(boundary => scope.ServiceProvider.GetRequiredKeyedService<DbContext>(boundary).Model.GetEntityTypes())
            .Where(entity => entity.GetTableName() is not null)
            .Select(entity => (Entity: entity.DisplayName(), Table: $"{entity.GetSchema() ?? "public"}.{entity.GetTableName()}"))
            .ToList();

        queried.Should().Contain(q => q.Table == "public.fee_ledger", "the control: Fee's [Table] reaches the model");
        queried.Where(q => !schema.Contains(q.Table)).Select(q => $"{q.Entity} -> {q.Table}").Should().BeEmpty(
            "a table EF Core queries and the migrator never creates answers 42P01 at the first read");
    }
}
