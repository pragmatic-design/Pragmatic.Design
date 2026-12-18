using System.Linq;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     The history of an <c>[Audited]</c> entity, member by member (#1137), at build: the members it records and how, their values in the same order,
///     the paged read and its route, and an <c>[AuditHistory]</c> that records nothing reported (PRAG0758), each with its control.
/// </summary>
/// <remarks>What a save writes and a reader sees is proved on the Showcase host; these pin the decisions taken at compile time.</remarks>
public class AnAuditedEntitysHistoryIsGeneratedTests
{
    private static readonly MetadataReference[] References =
    [
        GeneratorTestHelper.FromType<Pragmatic.Persistence.Entity.IEntity>(),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.Entity.AuditHistoryAttribute>(),
        GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Specification.Spec<>)),
        GeneratorTestHelper.FromType<Pragmatic.Actions.Attributes.BoundaryAttribute>(),
        GeneratorTestHelper.FromType<Pragmatic.Result.IError>(),
        GeneratorTestHelper.FromTypeAssembly(typeof(Pragmatic.Result.Result<,>)),
        GeneratorTestHelper.FromType<Pragmatic.Persistence.EFCore.PragmaticDbContextAttribute>(),
        GeneratorTestHelper.FromType<Pragmatic.Privacy.PersonalDataAttribute>(),
        GeneratorTestHelper.FromType<Microsoft.Extensions.DependencyInjection.IServiceCollection>(),
    ];

    private const string ACustomer = """
        public enum Tier { Bronze, Gold }

        [Entity]
        [Audited]
        public partial class Customer : IEntity
        {
            public string Name { get; set; } = "";

            [AuditHistory(ReadPermission = "shop.customer.read-tier-history")]
            public Tier Tier { get; set; }

            [AuditHistory(AuditValue.ChangedOnly)]
            public string Notes { get; set; } = "";

            [AuditHistory(AuditValue.Omitted)]
            public DateTimeOffset LastSeen { get; set; }

            [PersonalData(DataCategory.Contact)]
            public string Email { get; set; } = "";

            public List<string> Tags { get; set; } = [];

            public decimal? Credit { get; private set; }
        }
        """;

    private static string Source(string entities) => $$"""
        using System;
        using System.Collections.Generic;
        using Pragmatic.Actions.Attributes;
        using Pragmatic.Persistence.Entity;
        using Pragmatic.Privacy;

        namespace Shop
        {
            [Boundary]
            public partial class ShopBoundary;
        }

        namespace Shop.Entities
        {
            {{entities}}
        }
        """;

    private static SourceGenRunResult Run(string entities)
        => GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(Source(entities), References);

    /// <summary>
    ///     The errors in one generated file. The compilation as a whole lacks EF Core and the DI abstractions the repositories name, which this
    ///     test does not reference: the file under test compiles against what it needs, or names it here.
    /// </summary>
    private static string[] ErrorsIn(SourceGenRunResult result, string hint)
        => GeneratorTestHelper.GetCompilationErrors(result)
            .Where(d => d.Location.SourceTree?.FilePath.Contains(hint) == true)
            .Select(static d => d.ToString())
            .ToArray();

    /// <summary>
    ///     The members recorded, each as declared: in full, with a permission, only as changed, personal data; the omitted one, the collection and
    ///     the key are not listed, and the values are snapshotted in the list's order.
    /// </summary>
    [Fact]
    public void AnAuditedEntity_ListsItsMembersAsDeclared_AndCompiles()
    {
        var result = Run(ACustomer);

        ErrorsIn(result, "Customer.AuditHistory").Should().BeEmpty();
        var generated = GeneratorTestHelper.GetGeneratedSource(result, "Customer.AuditHistory");
        generated.Should().Contain("new(\"Name\", global::Pragmatic.Persistence.Entity.AuditValue.Full, null, false),");
        generated.Should().Contain("new(\"Tier\", global::Pragmatic.Persistence.Entity.AuditValue.Full, \"shop.customer.read-tier-history\", false),");
        generated.Should().Contain("new(\"Notes\", global::Pragmatic.Persistence.Entity.AuditValue.ChangedOnly, null, false),");
        generated.Should().Contain("new(\"Email\", global::Pragmatic.Persistence.Entity.AuditValue.Full, null, true),");
        generated.Should().Contain("new(\"Credit\", global::Pragmatic.Persistence.Entity.AuditValue.Full, null, false),");
        generated.Should().Contain("IAuditedEntity.AuditValues() => [Name, Tier, Notes, Email, Credit];");
        generated.Should().NotContain("\"LastSeen\"");
        generated.Should().NotContain("\"Tags\"");
        generated.Should().NotContain("\"PersistenceId\"");
        generated.Should().Contain("AuditHistory.ReadAsync(services, \"Customer\", id.ToString(), __auditMembers, query, ct)");
    }

    /// <summary>The read is an action routed under the boundary and the entity, behind the entity's read permission.</summary>
    [Fact]
    public void AnAuditedEntity_GetsItsHistoryRead_AndItCompiles()
    {
        var result = Run(ACustomer);

        ErrorsIn(result, "ReadCustomerHistoryAction").Should().BeEmpty();
        var action = GeneratorTestHelper.GetGeneratedSource(result, "ReadCustomerHistoryAction");
        action.Should().Contain("[global::Pragmatic.Persistence.Entity.BelongsTo<global::Shop.ShopBoundary>]");
        action.Should().Contain("GetByIdAsync(Id, ct)");
        action.Should().Contain("global::Shop.Entities.Customer.ReadHistoryAsync(_services, Id, query, ct)");
    }

    /// <summary>The control: an entity that is not audited gets neither the list nor the read.</summary>
    [Fact]
    public void AnEntityThatIsNotAudited_GetsNoHistory()
    {
        var result = Run("""
            [Entity]
            public partial class Customer : IEntity { public string Name { get; set; } = ""; }
            """);

        GeneratorTestHelper.GetGeneratedSourcesAsDictionary(result).Keys.Should()
            .NotContain(k => k.Contains("Customer.AuditHistory") || k.Contains("ReadCustomerHistoryAction"));
    }

    [Fact]
    public void AuditHistoryOnAnEntityThatIsNotAudited_IsReported()
    {
        var reported = GeneratorTestHelper.GetGeneratorDiagnostics(Run("""
            [Entity]
            public partial class Customer : IEntity
            {
                [AuditHistory(AuditValue.ChangedOnly)]
                public string Name { get; set; } = "";
            }
            """), "PRAG0758").ToArray();

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("'Customer' is not [Audited]");
    }

    [Fact]
    public void AuditHistoryOnAMemberThatHoldsNoSingleValue_IsReported()
    {
        var reported = GeneratorTestHelper.GetGeneratorDiagnostics(Run("""
            [Entity]
            [Audited]
            public partial class Customer : IEntity
            {
                [AuditHistory(AuditValue.ChangedOnly)]
                public List<string> Tags { get; set; } = [];
            }
            """), "PRAG0758").ToArray();

        reported.Should().ContainSingle();
        reported[0].GetMessage().Should().Contain("'Customer.Tags'");
    }

    /// <summary>The control for both: the declarations of a well-formed entity report nothing, the omitted member included.</summary>
    [Fact]
    public void AWellFormedAuditedEntity_ReportsNothing()
        => GeneratorTestHelper.GetGeneratorDiagnostics(Run(ACustomer), "PRAG0758").Should().BeEmpty();
}
