using System;
using System.Linq;
using Pragmatic.SourceGenerator.Tests.Features.Traits;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     A text <c>[Filter]</c> on a <c>[Query]</c> over a nullable member of the entity (#1181): <c>Contains</c> dereferences the column, so the
///     generated predicate guards the null, as the <c>[Resource]</c> read already did. On a query the transform never set the flag, and the
///     generated <c>e.Notes.Contains(…)</c> was CS8602, an error under <c>--warnaserror</c>.
/// </summary>
public class AQueryFilterOverANullableTextGuardsTheNullTests
{
    private const string Model = """
        using System;
        using Pragmatic.Persistence.Entity;
        using Pragmatic.Persistence.EFCore;
        using Pragmatic.Persistence.Query.Attributes;

        namespace TestApp;

        public sealed class SalesBoundary { }

        [Entity]
        [BelongsTo<SalesBoundary>]
        public partial class Order : IEntity
        {
            public string Reference { get; private set; } = "";
            public string? Notes { get; private set; }
        }

        [PragmaticDbContext("Sales")]
        public partial class SalesDbContext { }

        [Query<Order, Order>]
        public partial class FindOrders
        {
            [Filter(MapTo = nameof(Order.Notes))]
            public string? Remark { get; init; }

            [Filter(MapTo = nameof(Order.Reference))]
            public string? Code { get; init; }
        }
        """;

    [Fact]
    public void AFilterOverANullableMember_GuardsTheNull()
        => TheQuery().Should().Contain("e.Notes != null && e.Notes.Contains(");

    [Fact]
    public void AFilterOverANonNullableMember_HasNoGuard()
    {
        var query = TheQuery();

        query.Should().Contain("e.Reference.Contains(");
        query.Should().NotContain("e.Reference != null");
    }

    // A nullable warning stops an application built with warnings as errors, so warnings count here.
    [Fact]
    public void TheQuery_CompilesWithoutWarnings()
    {
        var warnings = TraitCompilationHarness.CompileAndCollectWarnings(Model, file => file.Contains("FindOrders.Query", StringComparison.Ordinal));

        warnings.Should().BeEmpty(TraitCompilationHarness.FormatErrors(warnings));
    }

    private static string TheQuery()
    {
        var (sources, _) = TraitCompilationHarness.Generate(Model);
        var generated = sources.FirstOrDefault(s => s.Key.Contains("FindOrders.Query.g.cs", StringComparison.Ordinal)).Value;
        generated.Should().NotBeNull("the query is generated at all, otherwise every assertion is about nothing");
        return generated!;
    }
}
