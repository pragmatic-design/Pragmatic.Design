// Pragmatic.SourceGen.Testing - In-memory build properties
// This file is linked into test projects, not compiled directly.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Pragmatic.SourceGen.Testing;

/// <summary>
///     The MSBuild properties a project exposes with <c>CompilerVisibleProperty</c>, held in memory for a generator run under test:
///     the generator reads each as <c>build_property.{Name}</c> from the global options.
/// </summary>
public sealed class InMemoryBuildProperties(IReadOnlyDictionary<string, string> properties) : AnalyzerConfigOptionsProvider
{
    private readonly Options _options = new(properties);

    /// <inheritdoc />
    public override AnalyzerConfigOptions GlobalOptions => _options;

    /// <inheritdoc />
    public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => _options;

    /// <inheritdoc />
    public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => _options;

    private sealed class Options(IReadOnlyDictionary<string, string> properties) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, out string value)
        {
            const string prefix = "build_property.";
            if (key.StartsWith(prefix, StringComparison.Ordinal)
                && properties.TryGetValue(key.Substring(prefix.Length), out var found))
            {
                value = found;
                return true;
            }

            value = string.Empty;
            return false;
        }
    }
}
