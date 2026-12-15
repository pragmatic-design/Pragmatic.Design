using Microsoft.CodeAnalysis;
using Pragmatic.Persistence.Entity;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     A query mapped in memory on the documents engine fills a navigation by reading the related document by its key. A navigation
///     declared with <c>ToLogicKey</c> (#1174) holds a code, not that key, so the query is <c>PRAG3108</c> with that reason, instead of
///     a mismatch of key types that names neither.
/// </summary>
public sealed class ALogicKeyNavigationOnTheDocumentsEngineIsReportedTests
{
    private const string DocumentsBridge = """
        namespace Pragmatic.Persistence.Documents
        {
            public static class PragmaticDocFilters { }
            public sealed class DocCompiledSpecification<T> { }
            public sealed class DocUnitOfWork { }
        }
        """;

    private const string Source = """
        using Pragmatic.Actions.Mutation;
        using Pragmatic.Mapping.Attributes;
        using Pragmatic.Persistence.Entity;
        using Pragmatic.Persistence.Query.Attributes;

        namespace Probe.Geography
        {
            [Entity]
            public partial class Country : IEntity
            {
                [LogicKey] public string Code { get; set; } = "";
                public string Name { get; set; } = "";
            }

            [Entity]
            [Relation.ManyToOne<Country>(ToLogicKey = true)]
            public partial class Address : IEntity { public string Street { get; set; } = ""; }

            [Entity]
            [Relation.ManyToOne<Country>]
            public partial class Office : IEntity { public string Floor { get; set; } = ""; }

            [MapFrom<Address>]
            public partial class AddressLine
            {
                public string Street { get; init; } = "";
                [MapProperty("Country.Name")] public string CountryName { get; init; } = "";
            }

            [MapFrom<Office>]
            public partial class OfficeLine
            {
                public string Floor { get; init; } = "";
                [MapProperty("Country.Name")] public string CountryName { get; init; } = "";
            }

            [Query<Address, AddressLine>(MapInMemory = true)]
            [EagerLoad("Country")]
            public partial class AddressLinesQuery { }

            [Query<Office, OfficeLine>(MapInMemory = true)]
            [EagerLoad("Country")]
            public partial class OfficeLinesQuery { }
        }

        """;

    [Fact]
    public void OnTheDocumentsEngine_AnInMemoryReadThroughALogicKey_IsPrag3108()
    {
        var result = GeneratorTestHelper.RunGeneratorWithInterceptors<PragmaticSourceGenerator>(Source + DocumentsBridge,
            "Pragmatic.Persistence.Documents.Generated", References);

        var reported = GeneratorTestHelper.GetGeneratorDiagnostics(result, "PRAG3108").ToList();
        reported.Select(d => d.GetMessage()).Should().ContainSingle("the control: OfficeLinesQuery reads Country by its id");
        reported[0].GetMessage().Should().Contain("AddressLinesQuery");
        reported[0].GetMessage().Should().Contain("Country refers to Country.Code (ToLogicKey)");
    }

    private static readonly MetadataReference[] References =
    [
        GeneratorTestHelper.FromType<EntityAttribute>(),
        GeneratorTestHelper.FromType<IEntity>(),
        GeneratorTestHelper.FromType<global::Pragmatic.Actions.Attributes.BoundaryAttribute>(),
        GeneratorTestHelper.FromType<global::Pragmatic.Persistence.Documents.DocSession>(),
        GeneratorTestHelper.FromType<global::Pragmatic.Mapping.Attributes.MapFromAttribute<object>>(),
        GeneratorTestHelper.FromType<global::Pragmatic.Actions.Mutation.EagerLoadAttribute>(),
        .. new[] { "Pragmatic.Specification", "Pragmatic.Abstractions", "Pragmatic.Persistence.Expressions", "System.Linq.Queryable", "System.Linq.Expressions", "System.ComponentModel.Annotations" }
            .Select(n => GeneratorTestHelper.TryGetAssemblyReference(n) ?? throw new InvalidOperationException($"'{n}' does not resolve in the test process."))
    ];
}
