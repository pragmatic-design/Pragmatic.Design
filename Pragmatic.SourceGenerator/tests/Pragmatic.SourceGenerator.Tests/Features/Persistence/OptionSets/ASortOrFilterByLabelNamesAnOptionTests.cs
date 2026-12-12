using Microsoft.CodeAnalysis;
using Pragmatic.Persistence.Entity;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence.OptionSets;

/// <summary>
///     <c>[Sort(ByLabel = true)]</c> and <c>[Filter(ByLabel = true)]</c> (#1134) compare the label of the option a member holds: a member that holds
///     none is refused (PRAG0654), with its control. On the Sql engine the label is a computed ordering key, compiled where the shape writes it; one
///     the engine cannot translate is refused where it is written (PRAG3042). The rows it orders and matches are in
///     <c>AnOptionsLabelOrdersAndFiltersTheRowsTests</c>, on the five databases.
/// </summary>
public class ASortOrFilterByLabelNamesAnOptionTests
{
    private const string SqlBridge = """
        namespace Pragmatic.Persistence.Sql
        {
            public static class PragmaticSqlFilters { }
            public class CompiledSpecification<T> { }
            public class SqlUnitOfWork { }
            public sealed class SqlOptionSet<TEnum, TOptions> where TEnum : struct, System.Enum { }
        }
        """;

    private const string Parcels = """
        using Pragmatic.Persistence.OptionSets;
        using Pragmatic.Persistence.Query;
        using Pragmatic.Persistence.Query.Attributes;

        namespace Probe.Labels
        {
            [OptionSet]
            public enum ParcelState { Packed, Shipped }

            [Pragmatic.Persistence.Entity.Entity]
            public partial class Parcel : Pragmatic.Persistence.Entity.IEntity
            {
                public string Code { get; set; } = "";
                public ParcelState State { get; set; }
            }

            [Query<Parcel>]
            public partial class ParcelsQuery
            {
                [Filter(MapTo = "{{filter}}", ByLabel = true)] public string? Label { get; init; }
                [Sort(MapTo = "{{sort}}", ByLabel = true)] public SortDirection? LabelSort { get; init; }
            }
        }
        """;

    [Theory]
    [InlineData("Code", "State")]
    [InlineData("State", "Code")]
    public void AMemberThatHoldsNoOption_IsRefused(string filter, string sort)
    {
        var result = Run(Parcels.Replace("{{filter}}", filter).Replace("{{sort}}", sort), sql: false);

        GeneratorTestHelper.GetGeneratorDiagnostics(result, "PRAG0654").Should().ContainSingle("Code is a string, which holds no option");
    }

    [Fact]
    public void AnEnumMarkedOptionSet_IsNotRefused()
    {
        var result = Run(Parcels.Replace("{{filter}}", "State").Replace("{{sort}}", "State"), sql: false);

        GeneratorTestHelper.GetGeneratorDiagnostics(result, "PRAG0654").Should().BeEmpty();
        GeneratorTestHelper.GetGeneratorDiagnostics(result, "PRAG0655").Should().BeEmpty("a [Query] computes the label");
    }

    /// <summary>A filter object reads [Filter] without ByLabel: the caller's text would be compared with the stored key.</summary>
    [Fact]
    public void OnAFilterObject_ByLabelIsRefused()
    {
        const string filter = """
            namespace Probe.Labels
            {
                [Pragmatic.Persistence.Query.Attributes.FilterDto<Parcel>]
                public partial class ParcelFilter
                {
                    [Pragmatic.Persistence.Query.Attributes.Filter(MapTo = "State", ByLabel = true)] public string? StateLabel { get; set; }
                }
            }
            """;
        var result = Run(Parcels.Replace("{{filter}}", "State").Replace("{{sort}}", "State") + filter, sql: false);

        GeneratorTestHelper.GetGeneratorDiagnostics(result, "PRAG0655").Should().ContainSingle()
            .Which.GetMessage().Should().Contain("ParcelFilter.StateLabel");
    }

    [Fact]
    public void OnTheSqlEngine_AnEnumsLabelIsACaseOfItsKeys()
    {
        var result = Run(Parcels.Replace("{{filter}}", "State").Replace("{{sort}}", "State"), sql: true);

        GeneratorTestHelper.GetGeneratorDiagnostics(result, "PRAG3042").Should().BeEmpty();
        var sources = GeneratorTestHelper.GetGeneratedSourcesAsDictionary(result);
        sources.Single(s => s.Key.Contains("ParcelsQuery.SqlQueryShape")).Value
            .Should().Contain("ordering.Then(e => global::Pragmatic.Persistence.OptionSets.OptionLabels.Label(e.State)");
        sources.Single(s => s.Key.Contains("_Infra.Sql.Interceptors")).Value
            .Should().Contain("SqlOrderKey K0 = new(\"CASE t.\\\"State\\\" WHEN {v:0} THEN {v:1} WHEN {v:2} THEN {v:3} END\"");
    }

    [Fact]
    public void OnTheSqlEngine_AKeyItCannotTranslate_IsRefusedWhereItIsWritten()
    {
        const string ordering = """
            namespace Probe.Labels
            {
                public static class Orderings
                {
                    public static Pragmatic.Persistence.Sql.Planning.SqlOrdering<Parcel> ByHash(Pragmatic.Persistence.Sql.Planning.SqlOrdering<Parcel> ordering)
                        => ordering.Then(e => e.Code.GetHashCode().ToString(), false);
                }
            }
            """;
        var result = Run(Parcels.Replace("{{filter}}", "State").Replace("{{sort}}", "State") + ordering, sql: true);

        GeneratorTestHelper.GetGeneratorDiagnostics(result, "PRAG3042").Should().ContainSingle()
            .Which.GetMessage().Should().Contain("Parcel");
    }

    private static SourceGenRunResult Run(string source, bool sql)
        => sql
            ? GeneratorTestHelper.RunGeneratorWithInterceptors<PragmaticSourceGenerator>(source + SqlBridge, "Pragmatic.Persistence.Sql.Generated",
                [.. References, GeneratorTestHelper.FromType<global::Pragmatic.Persistence.Sql.SqlSession>()])
            : GeneratorTestHelper.RunGenerator<PragmaticSourceGenerator>(source, [.. References, GeneratorTestHelper.FromType<global::Pragmatic.Persistence.EFCore.PragmaticDbContextAttribute>()]);

    private static readonly MetadataReference[] References =
    [
        GeneratorTestHelper.FromType<EntityAttribute>(),
        GeneratorTestHelper.FromType<IEntity>(),
        GeneratorTestHelper.FromType<global::Pragmatic.Actions.Attributes.BoundaryAttribute>(),
        GeneratorTestHelper.FromType<global::Pragmatic.Internationalization.Types.LocalizedString>(),
        .. ByName("Pragmatic.Specification", "Pragmatic.Abstractions", "Pragmatic.Persistence.Expressions", "System.Linq.Queryable", "System.Linq.Expressions", "System.Text.Json", "System.ComponentModel.Annotations")
    ];

    private static IEnumerable<MetadataReference> ByName(params string[] names)
        => names.Select(n => GeneratorTestHelper.TryGetAssemblyReference(n)
            ?? throw new InvalidOperationException($"'{n}' does not resolve in the test process."));
}
