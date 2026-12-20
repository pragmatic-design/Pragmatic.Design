using System.Data.Common;
using System.Globalization;
using System.Linq.Expressions;
using Pragmatic.Persistence.Expressions;
using Pragmatic.Persistence.Sql.Planning;
using Pragmatic.Persistence.Sql.Schema;

namespace Pragmatic.Persistence.Sql.Dynamic;

/// <summary>
///     The GroupBy and the Select of a report query (#1145), whose trees are built at run time from a definition, so no projection of the
///     generator's can read them: the key is a <see cref="ReportKey" /> set member by member (none set: one group of every row, no GROUP BY), and
///     the rows are a <see cref="ReportRow" /> whose columns are read by position, each as the type its binding has.
/// </summary>
internal static partial class DynamicPlanner
{
    private static bool IsReportKey(LambdaExpression lambda) => lambda.Body is MemberInitExpression { Type: var type } && type == typeof(ReportKey);

    private static ReportKeyParts ReportKeyOf(MemberInitExpression key, ExpressionTranslator translator, SqlEntityMap map)
    {
        var parts = new ReportKeyParts(key.Bindings.Count);
        foreach (var binding in key.Bindings)
        {
            if (binding is not MemberAssignment assignment)
                throw new NotSupportedException("A report key sets its parts by assignment.");
            parts.Add((binding.Member.Name, translator.Column(assignment.Expression)));
            parts.Columns.Add(Unconverted(assignment.Expression) is MemberExpression member ? map.Column(PathOf(member)) : null);
        }

        return parts;
    }

    /// <summary>The Select into report rows: each binding's column over the groups, and a reader that sets each one by position.</summary>
    private static (string Columns, Func<DbDataReader, SqlDialect, TResult> Read) ReportRows<TResult>(
        SqlEntityMap map, LambdaExpression lambda, IReadOnlyList<(string Name, string Column)> key, SqlDialect dialect, List<object?> values, List<SqlParamKind> kinds, List<string> joins, SqlCapture capture, SqlCallerFamilies families)
    {
        if (lambda.Body is not MemberInitExpression { Type: var type } rows || type != typeof(ReportRow) || key is not ReportKeyParts parts)
            throw new NotSupportedException("A Select on the groups of a report key projects a report row.");
        var translator = new ExpressionTranslator(map, lambda.Parameters[0], dialect, values, kinds, joins, capture, families: families).OverGroups(key);
        var columns = new List<string>(rows.Bindings.Count);
        var readers = new (int Slot, Type Type, SqlColumn? Column)[rows.Bindings.Count];
        for (var i = 0; i < rows.Bindings.Count; i++)
        {
            if (rows.Bindings[i] is not MemberAssignment assignment)
                throw new NotSupportedException("A report row sets its columns by assignment.");
            var value = Unconverted(assignment.Expression);
            columns.Add(translator.Column(value));
            var slot = int.Parse(assignment.Member.Name.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture);
            readers[i] = (slot, value.Type, ColumnOfValue(value, parts, map));
        }

        return (string.Join(", ", columns), (reader, d) =>
        {
            var row = new ReportRow();
            for (var i = 0; i < readers.Length; i++)
                row[readers[i].Slot] = ReportValue(reader, i, d, readers[i].Type, readers[i].Column);
            return (TResult)(object)row;
        });
    }

    /// <summary>The row's column a value reads, when it reads one as it is: a part of the key that is a column, or the minimum or maximum of one.</summary>
    private static SqlColumn? ColumnOfValue(Expression value, ReportKeyParts parts, SqlEntityMap map)
    {
        if (value is MemberExpression { Expression: MemberExpression { Member.Name: "Key" } } part)
            return parts.Columns[parts.FindIndex(p => p.Name == part.Member.Name)];
        if (value is MethodCallExpression { Method.Name: "Min" or "Max", Arguments: [_, var selector] }
            && Unconverted(selector) is LambdaExpression { Body: var body }
            && Unconverted(body) is MemberExpression member)
            return map.Column(PathOf(member));
        return null;
    }

    /// <summary>A value read as its binding's type: through the column's reader where there is one, else as the database returns the expression.</summary>
    private static object? ReportValue(DbDataReader reader, int ordinal, SqlDialect dialect, Type type, SqlColumn? column)
    {
        if (reader.IsDBNull(ordinal))
            return null;
        var target = Nullable.GetUnderlyingType(type) ?? type;
        if (column is not null && column.Read(reader, ordinal, dialect) is { } read)
            return read.GetType() == target ? read : Convert.ChangeType(read, target, CultureInfo.InvariantCulture);
        if (target == typeof(string))
            return SqlValue.NullableString(reader, ordinal);
        if (target == typeof(long))
            return Convert.ToInt64(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
        if (target == typeof(int))
            return Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture); // a count: COUNT(*) is a bigint on some databases
        if (target == typeof(decimal))
            return SqlValue.NullableDecimal(reader, ordinal, dialect);
        if (target == typeof(double))
            return Convert.ToDouble(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
        if (target == typeof(bool))
            return SqlValue.NullableBoolean(reader, ordinal, dialect);
        if (target == typeof(Guid))
            return SqlValue.NullableGuid(reader, ordinal, dialect);
        if (target == typeof(DateTimeOffset))
            return SqlValue.NullableDateTimeOffset(reader, ordinal, dialect);
        throw new NotSupportedException($"A report column of type {target.Name} is not read.");
    }

    private static Expression Unconverted(Expression node)
    {
        while (node is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked or ExpressionType.Quote } unary)
            node = unary.Operand;
        return node;
    }

    /// <summary>The member's path from the row: <c>Name</c>, or <c>Reference.Name</c> one navigation away.</summary>
    private static string PathOf(MemberExpression member)
        => Unconverted(member.Expression!) is MemberExpression hop ? $"{hop.Member.Name}.{member.Member.Name}" : member.Member.Name;
}
