using System.Globalization;
using System.Text.RegularExpressions;
using Pragmatic.Persistence.Sql.Filters;
using Pragmatic.Persistence.Sql.Planning;
using Pragmatic.Persistence.Sql.Schema;

namespace Pragmatic.Persistence.Sql.Dynamic;

/// <summary>
///     The filter families of one runtime statement: each Pragmatic entity it reads (its root, a to-one navigation's target) adds its slots after
///     the ones already there, and its text is renumbered to match, its <c>[VisibleBy]</c> dimensions shared by name. A generated plan numbers
///     the slots of every entity it reads the same way; this is what lets a joined entity keep its tenancy on the runtime path.
/// </summary>
internal sealed partial class SqlCallerFamilies(SqlDialect dialect)
{
    private readonly List<SqlFilterSlot> _slots = [];
    private readonly List<string> _dimensions = [];
    private readonly Dictionary<SqlEntityMap, int> _offsets = new(ReferenceEqualityComparer.Instance);

    /// <summary>True when <paramref name="map" /> is a Pragmatic entity whose families this statement can carry.</summary>
    public static bool Carries(SqlEntityMap map) => map is { CallerFiltered: true, Families: not null };

    /// <summary>The root's families, renumbered; null when it has none.</summary>
    public string? Root(SqlEntityMap map) => Renumbered(map, map.Families!.Root.For(dialect));

    /// <summary>A to-one navigation's target's families (its live rows, its tenancy) under the join's alias; null when it has none.</summary>
    public string? Target(SqlEntityMap map, string alias) => Renumbered(map, map.Families!.Target.For(dialect))?.Replace("t.\"", alias + ".\"", StringComparison.Ordinal);

    /// <summary>Rule <paramref name="rule" /> of <paramref name="map" /> in its slot, so a lifted rule is lifted here too.</summary>
    public string Rule(SqlEntityMap map, int rule, string predicate)
    {
        var slot = (Offset(map) + map.Families!.RuleSlots[rule]).ToString(CultureInfo.InvariantCulture);
        return "{f:" + slot + "}(" + predicate + "){/f:" + slot + "}";
    }

    /// <summary>The statement's filters, its caller's values numbered from <paramref name="values" />; null when no entity it reads has a family slot.</summary>
    public SqlPlanFilters? Filters(int values) => _slots.Count == 0 ? null : new SqlPlanFilters([.. _slots], values, [.. _dimensions]);

    /// <summary>The caller's values (tenant, user, scopes, instant) as the four parameters after the statement's own.</summary>
    public string WithCallerValues(string text, int values)
        => _slots.Count == 0
            ? text
            : text.Replace("{ft}", Parameter(values), StringComparison.Ordinal)
                .Replace("{fu}", Parameter(values + 1), StringComparison.Ordinal)
                .Replace("{fs}", Parameter(values + 2), StringComparison.Ordinal)
                .Replace("{fn}", Parameter(values + 3), StringComparison.Ordinal);

    private string? Renumbered(SqlEntityMap map, string? text)
    {
        var offset = Offset(map);
        if (text is null)
            return null;
        var families = map.Families!;
        text = SlotMark().Replace(text, m => m.Groups[1].Value + (offset + int.Parse(m.Groups[2].ValueSpan, CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture) + "}");
        return DimensionMark().Replace(text, m => "{fv:" + Dimension(families.Dimensions[int.Parse(m.Groups[1].ValueSpan, CultureInfo.InvariantCulture)]).ToString(CultureInfo.InvariantCulture) + "}");
    }

    /// <summary>Where <paramref name="map" />'s slots start in this statement: added at the end the first time it is read.</summary>
    private int Offset(SqlEntityMap map)
    {
        if (_offsets.TryGetValue(map, out var offset))
            return offset;
        offset = _slots.Count;
        _slots.AddRange(map.Families!.Slots);
        if (_slots.Count > 32)
            throw new NotSupportedException($"The entities this statement reads have {_slots.Count} filter slots, more than the 32 a statement holds: read them in separate statements.");
        _offsets[map] = offset;
        return offset;
    }

    private int Dimension(string name)
    {
        var index = _dimensions.IndexOf(name);
        if (index >= 0)
            return index;
        _dimensions.Add(name);
        return _dimensions.Count - 1;
    }

    private static string Parameter(int index) => "@p" + index.ToString(CultureInfo.InvariantCulture);

    [GeneratedRegex(@"(\{/?f:)(\d+)\}")]
    private static partial Regex SlotMark();

    [GeneratedRegex(@"\{fv:(\d+)\}")]
    private static partial Regex DimensionMark();
}
