using System.Linq;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     <c>[Reportable]</c> and <c>[EnableReportQueries]</c> (#1145) at build: a member the catalog cannot offer is reported (PRAG0768), a boundary
///     the attribute cannot apply to is reported (PRAG0769), each with its control, and an offered member is declared in the catalog.
/// </summary>
/// <remarks>
///     What a published query answers, and to whom, is proved on the Showcase host (<c>ReportQueriesTests</c>); these pin the decisions taken at
///     compile time.
/// </remarks>
public class ReportQueriesAreGeneratedOrReportedTests
{
    private static readonly MetadataReference[] References =
    [
        GeneratorTestHelper.FromType<Pragmatic.Persistence.Entity.IEntity>(),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.ReportQueries.ReportableAttribute>(),
        GeneratorTestHelper.FromType<Pragmatic.Actions.Attributes.BoundaryAttribute>(),
        GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Actions.Mutation.Mutation<>)),
        GeneratorTestHelper.FromType<Pragmatic.Result.IError>(),
        GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Result.Result<,>)),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.EFCore.PragmaticDbContextAttribute>(),
    ];

    private static string Source(string declarations) => $$"""
        using System;
        using System.Collections.Generic;
        using Pragmatic.Actions.Attributes;
        using Pragmatic.Persistence.Entity;
        using Pragmatic.Persistence.ReportQueries;

        namespace Shop
        {
            public enum Channel { Web, Store }

            public class Customer : IEntity
            {
                public Guid Id { get; set; }
                public string Country { get; set; } = "";
            }

            {{declarations}}
        }
        """;

    private static SourceGenRunResult Run(string declarations)
        => GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(Source(declarations), References);

    private static Diagnostic[] CannotReport(string declarations)
        => GeneratorTestHelper.GetGeneratorDiagnostics(Run(declarations), "PRAG0768").ToArray();

    /// <summary>The control for every refusal below: members a report reads, own and one reference away, are silent and declared.</summary>
    [Fact]
    public void ReportableMembers_AreDeclaredInTheCatalog_AndSilent()
    {
        var result = Run("""
            [Reportable("Customer.Country", Name = "CustomerCountry")]
            public class Order : IEntity
            {
                public Guid Id { get; set; }
                [Reportable] public decimal Total { get; set; }
                [Reportable] public DateTimeOffset PlacedAt { get; set; }
                [Reportable] public Channel Channel { get; set; }
                [Reportable(ReadPermission = "orders.margin.read")] public int? Margin { get; set; }
                public Customer? Customer { get; set; }
            }
            """);

        GeneratorTestHelper.GetGeneratorDiagnostics(result, "PRAG0768").Should().BeEmpty();
        var catalog = GeneratorTestHelper.GetGeneratedSourcesAsDictionary(result).Single(s => s.Key.Contains("ReportQueries.Sources")).Value;
        catalog.Should().Contain("[global::System.Runtime.CompilerServices.ModuleInitializer]");
        catalog.Should().Contain("ReportSource<global::Shop.Order>(\"Order\"");
        catalog.Should().Contain("(\"Total\", global::Pragmatic.Persistence.ReportQueries.ReportFieldKind.Decimal");
        catalog.Should().Contain("(\"PlacedAt\", global::Pragmatic.Persistence.ReportQueries.ReportFieldKind.Date");
        catalog.Should().Contain("(\"Channel\", global::Pragmatic.Persistence.ReportQueries.ReportFieldKind.Enum");
        catalog.Should().Contain("(\"CustomerCountry\", global::Pragmatic.Persistence.ReportQueries.ReportFieldKind.Text");
        catalog.Should().Contain("row.Customer!.Country");
        catalog.Should().Contain("\"orders.margin.read\"");
    }

    [Fact]
    public void AMemberOfAClassThatIsNotAnEntity_IsReported()
    {
        var reported = CannotReport("""
            public class Draft
            {
                [Reportable] public decimal Total { get; set; }
            }
            """);

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("'Draft' is not an entity");
    }

    [Fact]
    public void AMemberOfATypeAReportDoesNotRead_IsReported()
    {
        var reported = CannotReport("""
            public class Order : IEntity
            {
                public Guid Id { get; set; }
                [Reportable] public byte[] Signature { get; set; } = [];
            }
            """);

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("is not one a report reads");
    }

    [Fact]
    public void APathThroughACollection_IsReported()
    {
        var reported = CannotReport("""
            [Reportable("Customers.Country")]
            public class Order : IEntity
            {
                public Guid Id { get; set; }
                public List<Customer> Customers { get; set; } = [];
            }
            """);

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("is a collection");
    }

    [Fact]
    public void APathTwoReferencesAway_IsReported()
    {
        var reported = CannotReport("""
            [Reportable("Customer.Address.City")]
            public class Order : IEntity
            {
                public Guid Id { get; set; }
                public Customer? Customer { get; set; }
            }
            """);

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("one reference away");
    }

    [Fact]
    public void APathToAMemberThatDoesNotExist_IsReported()
    {
        var reported = CannotReport("""
            [Reportable("Customer.Region")]
            public class Order : IEntity
            {
                public Guid Id { get; set; }
                public Customer? Customer { get; set; }
            }
            """);

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("'Customer' has no member 'Region'");
    }

    /// <summary>A [Lookup] reference is resolved from the cache in memory, so no engine can group by one of its members.</summary>
    [Fact]
    public void APathThroughALookup_IsReported()
    {
        var reported = CannotReport("""
            [Pragmatic.Persistence.Entity.Lookup]
            public class Region : IEntity
            {
                public Guid Id { get; set; }
                public string Name { get; set; } = "";
            }

            [Reportable("Region.Name")]
            public class Order : IEntity
            {
                public Guid Id { get; set; }
                public Region? Region { get; set; }
            }
            """);

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("is a [Lookup]");
    }

    [Fact]
    public void TwoMembersOfferedUnderOneName_AreReported()
    {
        var reported = CannotReport("""
            public class Order : IEntity
            {
                public Guid Id { get; set; }
                [Reportable(Name = "Amount")] public decimal Total { get; set; }
                [Reportable(Name = "Amount")] public decimal Net { get; set; }
            }
            """);

        reported.Should().NotBeEmpty();
        reported[0].GetMessage().Should().Contain("Amount");
    }

    [Fact]
    public void EnableReportQueries_OnAClassThatIsNotABoundary_IsReported()
    {
        var reported = GeneratorTestHelper.GetGeneratorDiagnostics(Run("""
            [EnableReportQueries]
            public partial class ShopSettings;
            """), "PRAG0769").ToArray();

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("ShopSettings");
    }

    /// <summary>The control: the same attribute on a boundary is silent, and its operations and permissions are generated.</summary>
    [Fact]
    public void EnableReportQueries_OnABoundary_IsSilent_AndGeneratesItsOperations()
    {
        var result = Run("""
            [Boundary]
            [EnableReportQueries]
            public partial class ShopBoundary;
            """);

        GeneratorTestHelper.GetGeneratorDiagnostics(result, "PRAG0769").Should().BeEmpty();
        var sources = GeneratorTestHelper.GetGeneratedSourcesAsDictionary(result);
        sources.Keys.Should().Contain(k => k.Contains("RunShopReportQueryAction"));
        sources.Keys.Should().Contain(k => k.Contains("PublishShopReportQueryAction"));
        string.Concat(sources.Values).Should().Contain("\"shop.reports.publish\"");
    }
}
