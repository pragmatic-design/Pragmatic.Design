using System.Linq.Expressions;
using System.Reflection;
using Pragmatic.Persistence.Expressions;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     The members of <see cref="ReportKey" /> and <see cref="ReportRow" />, taken from lambdas the compiler wrote rather than looked up by
///     name: a composed query binds its parts to them.
/// </summary>
internal static class ReportSlots
{
    private static readonly MemberInitExpression KeySample = (MemberInitExpression)((Expression<Func<ReportKey>>)(static () => new ReportKey
    {
        T0 = null, T1 = null, T2 = null, T3 = null,
        L0 = null, L1 = null, L2 = null, L3 = null,
        D0 = null, D1 = null, D2 = null, D3 = null,
        B0 = null, B1 = null, B2 = null, B3 = null,
        G0 = null, G1 = null, G2 = null, G3 = null,
    })).Body;

    private static readonly MemberInitExpression RowSample = (MemberInitExpression)((Expression<Func<ReportRow>>)(static () => new ReportRow
    {
        V0 = null, V1 = null, V2 = null, V3 = null, V4 = null, V5 = null, V6 = null, V7 = null, V8 = null, V9 = null, V10 = null, V11 = null,
    })).Body;

    /// <summary>The key's constructor.</summary>
    public static NewExpression NewKey => KeySample.NewExpression;

    /// <summary>The row's constructor.</summary>
    public static NewExpression NewRow => RowSample.NewExpression;

    /// <summary>The key's slot for part <paramref name="index" /> of a kind: <c>T</c>, <c>L</c>, <c>D</c>, <c>B</c> or <c>G</c>.</summary>
    public static MemberInfo Key(char slot, int index)
    {
        var group = slot switch { 'T' => 0, 'L' => 1, 'D' => 2, 'B' => 3, 'G' => 4, _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, null) };
        return KeySample.Bindings[group * ReportKey.Parts + index].Member;
    }

    /// <summary>The row's column <paramref name="index" />.</summary>
    public static MemberInfo Row(int index) => RowSample.Bindings[index].Member;
}
