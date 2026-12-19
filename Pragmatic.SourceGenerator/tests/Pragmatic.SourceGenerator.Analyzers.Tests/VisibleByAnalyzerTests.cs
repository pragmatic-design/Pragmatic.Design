using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.SourceGenerator.Analyzers.Tests;

/// <summary>
///     PRAG0764–PRAG0766: <c>[VisibleBy&lt;TDimension&gt;(property)]</c> names a dimension, a property of the entity, and one that holds the
///     dimension's key. Each is a filter the generator would otherwise write over nothing, or not compile.
/// </summary>
public class VisibleByAnalyzerTests
{
    // The contract, by the names the analyzer keys on, so the test needs no reference to Pragmatic.Persistence.
    private const string Stubs = """
        namespace Pragmatic.Persistence.Visibility
        {
            public interface IVisibilityDimension<TKey> { }
        }
        namespace Pragmatic.Persistence.Entity
        {
            [System.AttributeUsage(System.AttributeTargets.Class, AllowMultiple = true)]
            public sealed class VisibleByAttribute<TDimension>(string property) : System.Attribute where TDimension : class
            {
                public string Property { get; } = property;
            }
        }
        namespace App
        {
            public sealed class Site : Pragmatic.Persistence.Visibility.IVisibilityDimension<System.Guid> { }
            public sealed class Team : Pragmatic.Persistence.Visibility.IVisibilityDimension<int> { }
            public sealed class NotOne { }
        }
        """;

    private static async Task<string[]> RunAsync(string appSource)
    {
        var tree = CSharpSyntaxTree.ParseText(Stubs + "\n" + appSource, new CSharpParseOptions(LanguageVersion.Latest));
        var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        var references = new[]
        {
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
            MetadataReference.CreateFromFile(Path.Combine(runtimeDir, "System.Runtime.dll")),
            MetadataReference.CreateFromFile(Path.Combine(runtimeDir, "netstandard.dll"))
        };
        var compilation = CSharpCompilation.Create("VisibleByTest", [tree], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var diagnostics = await compilation.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new VisibleByAnalyzer())).GetAnalyzerDiagnosticsAsync();
        return [.. diagnostics.Select(d => d.Id).OrderBy(id => id)];
    }

    [Fact]
    public async Task AColumnOfTheKey_OrItsNullable_IsAccepted()
    {
        var ids = await RunAsync("""
            namespace App
            {
                [Pragmatic.Persistence.Entity.VisibleBy<Site>(nameof(SiteId))]
                [Pragmatic.Persistence.Entity.VisibleBy<Team>(nameof(TeamId))]
                public class Order { public System.Guid? SiteId { get; set; } public int TeamId { get; set; } }
            }
            """);

        ids.Should().BeEmpty("a nullable Guid holds a Guid dimension, an int column an int one");
    }

    [Fact]
    public async Task ATypeThatIsNotADimension_IsPRAG0764()
    {
        var ids = await RunAsync("""
            namespace App
            {
                [Pragmatic.Persistence.Entity.VisibleBy<NotOne>(nameof(SiteId))]
                public class Order { public System.Guid SiteId { get; set; } }
            }
            """);

        ids.Should().Equal(["PRAG0764"]);
    }

    [Fact]
    public async Task APropertyTheEntityDoesNotHave_IsPRAG0765()
    {
        var ids = await RunAsync("""
            namespace App
            {
                [Pragmatic.Persistence.Entity.VisibleBy<Site>("Location")]
                public class Order { public System.Guid SiteId { get; set; } }
            }
            """);

        ids.Should().Equal(["PRAG0765"]);
    }

    [Fact]
    public async Task AColumnOfAnotherType_IsPRAG0766()
    {
        var ids = await RunAsync("""
            namespace App
            {
                [Pragmatic.Persistence.Entity.VisibleBy<Site>(nameof(SiteId))]
                [Pragmatic.Persistence.Entity.VisibleBy<Team>(nameof(TeamCode))]
                public class Order { public string SiteId { get; set; } = ""; public long TeamCode { get; set; } }
            }
            """);

        ids.Should().Equal(["PRAG0766", "PRAG0766"], "a string column for a Guid key, a long for an int");
    }
}
