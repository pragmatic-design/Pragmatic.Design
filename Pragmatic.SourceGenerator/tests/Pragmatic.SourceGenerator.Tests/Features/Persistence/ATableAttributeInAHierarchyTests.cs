using Microsoft.CodeAnalysis;
using Pragmatic.Actions.Attributes;
using Pragmatic.Composition.Attributes;
using Pragmatic.Persistence.Entity;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     In a hierarchy, <c>[Table]</c> names the table EF Core maps: on the root, the hierarchy's table; on a derived type of a TPT or
///     TPC hierarchy, that type's own table.
/// </summary>
/// <remarks>
///     The migration schema already read the attribute on every one of them, so the migrator created the declared table while EF Core
///     queried the pluralised name: 42P01 on the first read of the hierarchy.
/// </remarks>
public class ATableAttributeInAHierarchyTests
{
    private static readonly MetadataReference[] References =
    [
        GeneratorTestHelper.FromType<IEntity>(),
        GeneratorTestHelper.FromType<EntityAttribute>(),
        GeneratorTestHelper.FromType<BoundaryAttribute>(),
        GeneratorTestHelper.FromType<ModuleAttribute>(),
        GeneratorTestHelper.FromType<System.ComponentModel.DataAnnotations.Schema.TableAttribute>(),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.EFCore.PragmaticDbContextAttribute>()
    ];

    private static Dictionary<string, string> Run(string strategy) =>
        GeneratorTestHelper.GetGeneratedSourcesAsDictionary(GeneratorTestHelper.RunGeneratorAsHost<PragmaticSourceGenerator>($$"""
            using System;
            using System.ComponentModel.DataAnnotations.Schema;
            using Pragmatic.Actions.Attributes;
            using Pragmatic.Composition.Attributes;
            using Pragmatic.Persistence.Entity;

            namespace Contoso.Billing;

            [Boundary]
            public partial class BillingBoundary;

            [Entity]
            [Table("fee_ledger")]
            [Inheritance(InheritanceStrategy.{{strategy}})]
            public partial class Fee : IEntity
            {
                public decimal Amount { get; private set; }
            }

            [Entity]
            [Table("service_charges")]
            public partial class ServiceFee : Fee
            {
                public string ServiceName { get; private set; } = "";
            }

            [Entity]
            public partial class CancellationFee : Fee
            {
                public decimal PenaltyRate { get; private set; }
            }

            public static class Program { public static void Main() { } }
            """, References));

    private static string Single(Dictionary<string, string> sources, string hint)
        => sources.Single(kv => kv.Key.EndsWith(hint, StringComparison.Ordinal)).Value;

    [Theory]
    [InlineData("Tph")]
    [InlineData("Tpt")]
    [InlineData("Tpc")]
    public void TheRootsTable_IsTheOneItsAttributeNames(string strategy)
    {
        Single(Run(strategy), "EntityConfig.Contoso.Billing.Fee.g.cs")
            .Should().Contain("builder.ToTable(\"fee_ledger\");", "the root owns the hierarchy's table, and [Table] names it");
    }

    [Theory]
    [InlineData("Tpt")]
    [InlineData("Tpc")]
    public void ADerivedTypesTable_IsTheOneItsAttributeNames(string strategy)
    {
        var mapping = Single(Run(strategy), "Fee.InheritanceMapping.g.cs");

        mapping.Should().Contain("modelBuilder.Entity<global::Contoso.Billing.ServiceFee>().ToTable(\"service_charges\");",
            "a derived type with a table of its own takes the name its attribute declares");
        mapping.Should().Contain("modelBuilder.Entity<global::Contoso.Billing.CancellationFee>().ToTable(\"CancellationFees\");",
            "the control: without the attribute the name is still the pluralised one");
    }
}
