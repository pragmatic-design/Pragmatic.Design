using Microsoft.CodeAnalysis;
using Pragmatic.Persistence.Entity;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence;

/// <summary>
///     A <c>Spec&lt;T&gt;.Where</c> on an entity the Sql engine serves whose call does not bind (#1180): its lambda names a type the compilation
///     lacks. The engine cannot compile the leaf, so it says so at the call (PRAG3031, which becomes PRAG3032 when the call is in a file the
///     generator wrote) instead of skipping it as an unrelated <c>Where</c>, which left a read that failed only when it ran.
/// </summary>
/// <remarks>The Sql bridge is declared by the types the generator recognises it by, as in <see cref="AGridLeavesAProjectableMemberOutOnTheEnginesTests" />.</remarks>
public class ASpecificationThatDoesNotBindIsReportedOnTheSqlEngineTests
{
    private const string SqlBridge = """
        namespace Pragmatic.Persistence.Sql
        {
            public static class PragmaticSqlFilters { }
            public class CompiledSpecification<T> { }
            public class SqlUnitOfWork { }
        }
        """;

    private const string Hotel = """
        namespace Probe.Unbound
        {
            [Pragmatic.Persistence.Entity.Entity]
            public partial class Hotel : Pragmatic.Persistence.Entity.IEntity
            {
                public string Name { get; set; } = "";
            }
        }
        """;

    [Fact]
    public void ASpecWhereThatDoesNotBind_IsReportedAtTheCall()
    {
        var result = Run("""
            namespace Probe.Unbound
            {
                public static class HotelSpecs
                {
                    public static object Named => Pragmatic.Specification.Spec<Hotel>.Where(h => h.Name == MissingOptions.Default);
                }
            }
            """);

        List<Diagnostic> reports = [.. GeneratorTestHelper.GetGeneratorDiagnostics(result, "PRAG3031")];
        reports.Should().ContainSingle("the leaf the engine cannot compile is reported, not skipped");
        reports[0].GetMessage().Should().Contain("Hotel");
        reports[0].Location.SourceSpan.Length.Should().BeGreaterThan(0, "the report points at the call");
    }

    [Fact]
    public void AWhereOnAnotherTypeThatDoesNotBind_IsNotReported()
    {
        var result = Run("""
            using System.Linq;

            namespace Probe.Unbound
            {
                public static class HotelLists
                {
                    public static object Named => new System.Collections.Generic.List<Hotel>().Where(h => h.Name == MissingOptions.Default);
                }
            }
            """);

        GeneratorTestHelper.GetGeneratorDiagnostics(result, "PRAG3031").Should().BeEmpty("a Where that is not Spec<T>.Where is not the engine's");
    }

    private static SourceGenRunResult Run(string source)
        => GeneratorTestHelper.RunGeneratorWithInterceptors<PragmaticSourceGenerator>(Hotel + SqlBridge + source, "Pragmatic.Persistence.Sql.Generated",
            [.. References, GeneratorTestHelper.FromType<global::Pragmatic.Persistence.Sql.SqlSession>()]);

    private static readonly MetadataReference[] References =
    [
        GeneratorTestHelper.FromType<EntityAttribute>(),
        GeneratorTestHelper.FromType<IEntity>(),
        GeneratorTestHelper.FromType<global::Pragmatic.Actions.Attributes.BoundaryAttribute>(),
        .. ByName("Pragmatic.Specification", "Pragmatic.Abstractions", "Pragmatic.Persistence.Expressions", "System.Linq", "System.Linq.Queryable", "System.Linq.Expressions",
            "System.Collections", "System.Text.Json", "System.ComponentModel.Annotations")
    ];

    private static IEnumerable<MetadataReference> ByName(params string[] names)
        => names.Select(n => GeneratorTestHelper.TryGetAssemblyReference(n)
            ?? throw new InvalidOperationException($"'{n}' does not resolve in the test process."));
}
