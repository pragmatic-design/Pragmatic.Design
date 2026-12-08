using System.Linq.Expressions;

namespace Pragmatic.Persistence.Sql.Dynamic;

/// <summary>
///     A lambda over the groups of a GroupBy (a Where on them is the HAVING, an OrderBy orders them): <c>g.Key</c> is the key's column,
///     <c>g.Key.Member</c> one column of a composite key, and <c>g.Count()</c>, <c>g.Count(pred)</c>, <c>g.Sum/Min/Max/Average(x =&gt; value)</c> the
///     aggregates the generator renders, over the row under this translator's alias.
/// </summary>
internal sealed partial class ExpressionTranslator
{
    private IReadOnlyList<(string Name, string Column)>? _groupKey; // over groups: the key's parts (a scalar key is one part, unnamed)

    /// <summary>This translator over the groups whose key is <paramref name="key" />: its parameter is the group.</summary>
    public ExpressionTranslator OverGroups(IReadOnlyList<(string Name, string Column)> key)
    {
        _groupKey = key;
        return this;
    }

    private bool IsGroup(Expression? node) => _groupKey is not null && node is not null && Strip(node) == _parameter;

    /// <summary>One column of a composite key, by its member's name (an anonymous key's, or a tuple's <c>ItemN</c>: its names do not reach the tree).</summary>
    private string KeyPart(MemberExpression part)
    {
        for (var i = 0; i < _groupKey!.Count; i++)
        {
            if (_groupKey[i].Name == part.Member.Name || part.Member.Name == "Item" + (i + 1))
                return _groupKey[i].Column;
        }

        throw Unsupported(part, $"'{part.Member.Name}' is not a member of the group key");
    }

    private string GroupAggregate(MethodCallExpression call)
    {
        var name = call.Method.Name;
        var lambda = call.Arguments.Count > 1 ? Strip(call.Arguments[1]) as LambdaExpression ?? throw Unsupported(call, $"{name} on a group takes a lambda written in place") : null;
        var row = lambda is null ? null : new ExpressionTranslator(_map, lambda.Parameters[0], _dialect, _values, _kinds, _joins, _capture, _innerAliases, _alias);
        switch (name)
        {
            case "Count" or "LongCount":
                return row is null ? "COUNT(*)" : $"COUNT(CASE WHEN {row.Predicate(lambda!.Body)} THEN 1 END)";
            case "Sum" or "Min" or "Max" or "Average":
            {
                if (row is null)
                    throw Unsupported(call, $"{name} on a group takes a lambda selecting the value (g.{name}(x => x.Column))");
                var value = row.Column(lambda!.Body);
                var integer = Nullable.GetUnderlyingType(lambda.Body.Type) ?? lambda.Body.Type;
                if (name == "Average" && (integer == typeof(int) || integer == typeof(long) || integer == typeof(short) || integer == typeof(byte)))
                    value += " * 1E0"; // LINQ's mean of integers is a double: SQL Server's AVG over them an integer
                return $"{(name == "Average" ? "AVG" : name.ToUpperInvariant())}({value})";
            }

            default:
                throw Unsupported(call, $"'{name}' on a group is not translated on the runtime path (g.Count(), g.Count(pred), g.Sum/Min/Max/Average(x => value))");
        }
    }
}
