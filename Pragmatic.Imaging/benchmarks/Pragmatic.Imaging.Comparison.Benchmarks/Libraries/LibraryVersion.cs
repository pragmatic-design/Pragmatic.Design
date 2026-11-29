using System.Reflection;

namespace Pragmatic.Imaging.Comparison.Benchmarks.Libraries;

/// <summary>A library's version for the report: its assembly's informational version, without the commit after the '+'.</summary>
public static class LibraryVersion
{
    public static string Of(Type type)
    {
        var version = type.Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?";
        var plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? version : version[..plus];
    }
}
