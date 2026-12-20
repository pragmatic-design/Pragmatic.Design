using System.Collections.Concurrent;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     The entities report queries may read, by name: the generator's <c>[ModuleInitializer]</c> declares each module's catalogs here, so an entity
///     of a referenced module is known before any query names it.
/// </summary>
public static class ReportSources
{
    private static readonly ConcurrentDictionary<string, IReportSource> Declared = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Declares <paramref name="source" />; a second declaration under its name replaces the first.</summary>
    public static void Declare(IReportSource source)
    {
        Ensure.Ensure.ThrowIfNull(source);
        Declared[source.Name] = source;
    }

    /// <summary>The source named <paramref name="name" />, or null when no module declared one.</summary>
    public static IReportSource? Find(string? name) => name is not null && Declared.TryGetValue(name, out var source) ? source : null;

    /// <summary>Every declared source, by name.</summary>
    public static IReadOnlyList<IReportSource> All => [.. Declared.Values.OrderBy(s => s.Name, StringComparer.Ordinal)];
}
