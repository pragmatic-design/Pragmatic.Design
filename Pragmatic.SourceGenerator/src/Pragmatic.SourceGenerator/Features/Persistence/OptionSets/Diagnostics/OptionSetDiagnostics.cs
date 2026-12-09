using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Diagnostics;

/// <summary>What an enum marked <c>[OptionSet]</c> cannot declare.</summary>
internal static class OptionSetDiagnostics
{
    /// <summary>PRAG0643: two values of an option set have the same key, so a stored key would not say which one it is.</summary>
    public static readonly DiagnosticDescriptor DuplicateKey = DiagnosticFactory.Error(
        "PRAG0643",
        "Two values of an option set have the same key",
        "[OptionSet] on '{0}': the key '{1}' names two values — give one of them another key with [Option(\"…\")]",
        "A row stores the key, not the number: two values with one key would read back as the same value.");

    /// <summary>PRAG0644: an option set on a [Flags] enum, whose combinations have no single key.</summary>
    public static readonly DiagnosticDescriptor FlagsEnum = DiagnosticFactory.Error(
        "PRAG0644",
        "An option set cannot be a [Flags] enum",
        "[OptionSet] on '{0}': a [Flags] enum holds combinations of values, and an option set stores one key per row — remove one of the two attributes",
        "An option is one choice from a list; a combination of flags is several, and has no key of its own.");
}
