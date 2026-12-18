using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGenerator.Tests.Features.Traits;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence.CustomFields;

/// <summary>
///     A query answering a DTO of a <c>[HasCustomFields]</c> entity: the projection carries the values, and the invoker keeps, after the read,
///     the ones the caller may read (#1135).
/// </summary>
/// <remarks>
///     That a field the caller may not read is absent from the answer is proved on the Showcase host, on EF Core and the Sql engine; this pins
///     what the generator writes, and what it refuses.
/// </remarks>
public class AQueryKeepsTheCallersCustomFieldsTests
{
    private const string Model = """
        using System;
        using Pragmatic.Actions.Attributes;
        using Pragmatic.Mapping.Attributes;
        using Pragmatic.Persistence.CustomFields;
        using Pragmatic.Persistence.Entity;
        using Pragmatic.Persistence.EFCore;
        using Pragmatic.Persistence.Query.Attributes;

        namespace TestApp
        {
            [Boundary]
            public partial class SalesBoundary { }

            [Entity]
            [BelongsTo<SalesBoundary>]
            [HasCustomFields]
            public partial class Customer : IEntity
            {
                public Guid Id { get; set; }
                public Guid PersistenceId { get => Id; set => Id = value; }
                public string Name { get; set; } = "";
            }

            [PragmaticDbContext("Sales")]
            public partial class SalesDbContext { }

            [Query<Customer, CustomerDto>]
            public partial class SearchCustomersQuery
            {
                [Filter]
                public string? Name { get; set; }
            }
        }
        """;

    private static string Dto(string customFields) => $$"""

        namespace TestApp
        {
            [MapFrom<Customer>]
            [GenerateProjection]
            public partial class CustomerDto
            {
                public Guid Id { get; init; }
                public string Name { get; init; } = "";
                {{customFields}}
            }
        }
        """;

    private const string Settable = "public CustomFieldValues CustomFields { get; set; } = new();";

    [Fact]
    public void TheInvoker_KeepsTheCallersPart()
    {
        var invoker = Generated(Model + Dto(Settable), "SearchCustomersQuery.QueryInvoker.g.cs");

        invoker.Should().Contain("CustomFieldSources.KeepReadableAsync<global::TestApp.CustomerDto>(");
        invoker.Should().Contain("typeof(global::TestApp.Customer), answer,");
    }

    /// <summary>The control: a DTO that does not carry the values is not filtered.</summary>
    [Fact]
    public void ADtoWithoutTheValues_IsNotFiltered()
    {
        Generated(Model + Dto(""), "SearchCustomersQuery.QueryInvoker.g.cs").Should().NotContain("KeepReadableAsync");
    }

    /// <summary>The values are one column read whole: the projection names them, or every projected read answers none.</summary>
    [Fact]
    public void TheProjection_CarriesTheValues()
    {
        var mapping = Generated(Model + Dto(Settable), "CustomerDto.Mapping.g.cs");
        var projection = mapping.Substring(mapping.IndexOf("Projection {", System.StringComparison.Ordinal));

        projection.Should().Contain("CustomFields = entity.CustomFields,");
    }

    [Theory]
    [InlineData("public CustomFieldValues CustomFields { get; init; } = new();")]
    [InlineData("public CustomFieldValues CustomFields { get; } = new();")]
    public void AMemberTheReadCannotSet_IsPRAG0751(string declaration)
    {
        var (_, diagnostics) = TraitCompilationHarness.Generate(Model + Dto(declaration));

        Ids(diagnostics).Should().Contain("PRAG0751");
    }

    /// <summary>The control: the settable form is not reported.</summary>
    [Fact]
    public void TheSettableForm_IsNotReported()
    {
        var (_, diagnostics) = TraitCompilationHarness.Generate(Model + Dto(Settable));

        Ids(diagnostics).Should().NotContain("PRAG0751");
    }

    private static string Generated(string source, string hintSuffix)
    {
        var (sources, _) = TraitCompilationHarness.Generate(source);
        var matches = sources.Where(pair => pair.Key.EndsWith(hintSuffix, System.StringComparison.Ordinal)).ToList();
        matches.Should().ContainSingle(string.Join(", ", sources.Keys));
        return matches[0].Value;
    }

    private static IEnumerable<string> Ids(IEnumerable<Diagnostic> diagnostics) => diagnostics.Select(d => d.Id);
}
