using System.Reflection;
using Microsoft.CodeAnalysis;
using Pragmatic.Internationalization.Providers;
using Pragmatic.Persistence.OptionSets;
using Pragmatic.SourceGen.Testing;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.SourceGenerator.Tests.Features.Persistence.OptionSets;

/// <summary>Runs the real generator over an option-set enum and loads what it compiles to, so a test executes the generated code.</summary>
internal static class OptionSetCompilation
{
    public const string OrderStatus = """
        using Pragmatic.Persistence.OptionSets;

        namespace Shop.Orders.Enums;

        [OptionSet]
        public enum OrderStatus
        {
            Draft = 0,
            [Option("sent")] Submitted = 1,
            [Option(Active = false)] OnHold = 2,
        }
        """;

    private static readonly Lazy<Assembly> Compiled = new(() => Compile(OrderStatus));

    /// <summary>The compiled <c>Shop.Orders.Enums</c> assembly.</summary>
    public static Assembly Assembly => Compiled.Value;

    public static Type Type(string fullName)
        => Assembly.GetType(fullName) ?? throw new InvalidOperationException($"The generator wrote no {fullName}.");

    public static Assembly Compile(string source) => Compile(source, []);

    /// <summary>Compiles with additional files beside the source: translation files, for the labels.</summary>
    public static Assembly Compile(string source, IEnumerable<(string Path, string Content)> files, params Type[] references)
    {
        var result = GeneratorTestHelper.RunGeneratorWithFiles<PragmaticSourceGenerator>(
            source,
            files,
            [
                GeneratorTestHelper.FromTypeAssembly(typeof(OptionSetAttribute)),
                GeneratorTestHelper.FromTypeAssembly(typeof(ILocalizationProvider)),
                GeneratorTestHelper.FromTypeAssembly(typeof(System.Text.Json.Serialization.JsonConverter<int>)),
                .. references.Select(GeneratorTestHelper.FromTypeAssembly),
            ]);

        result.OutputCompilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Should().BeEmpty();

        using var stream = new MemoryStream();
        var emit = result.OutputCompilation.Emit(stream);
        emit.Success.Should().BeTrue(string.Join("; ", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        return Assembly.Load(stream.ToArray());
    }
}
