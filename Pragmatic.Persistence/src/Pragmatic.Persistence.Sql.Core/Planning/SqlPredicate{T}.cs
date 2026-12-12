using System.Collections;
using System.Globalization;
using System.Text;

namespace Pragmatic.Persistence.Sql.Planning;

/// <summary>The predicate over <typeparamref name="T" />'s rows: what a chain on <typeparamref name="T" /> takes with <c>Matching</c>.</summary>
public abstract class SqlPredicate<T> : SqlPredicate
{
    /// <summary>Every row.</summary>
    public static SqlPredicate<T> True { get; } = new TrueNode();

    /// <summary>A compiled leaf and its values, in token order.</summary>
    public static SqlPredicate<T> Leaf(SqlCompiledPredicate fragment, object?[] values) => new LeafNode(fragment, values);

    public static SqlPredicate<T> And(SqlPredicate<T> left, SqlPredicate<T> right) => new BinaryNode(" AND ", left, right);

    public static SqlPredicate<T> Or(SqlPredicate<T> left, SqlPredicate<T> right) => new BinaryNode(" OR ", left, right);

    public static SqlPredicate<T> Not(SqlPredicate<T> inner) => new NotNode(inner);

    public override void Render(SqlDialect dialect, string alias, StringBuilder text, List<(SqlParamKind Kind, object? Value)> values, int firstParameter)
        => Write(dialect, alias, text, values, firstParameter);

    private protected abstract void Write(SqlDialect dialect, string alias, StringBuilder text, List<(SqlParamKind Kind, object? Value)> values, int firstParameter);

    private sealed class TrueNode : SqlPredicate<T>
    {
        private protected override void Write(SqlDialect dialect, string alias, StringBuilder text, List<(SqlParamKind Kind, object? Value)> values, int firstParameter)
            => text.Append("(1 = 1)");
    }

    private sealed class BinaryNode(string connective, SqlPredicate<T> left, SqlPredicate<T> right) : SqlPredicate<T>
    {
        private protected override void Write(SqlDialect dialect, string alias, StringBuilder text, List<(SqlParamKind Kind, object? Value)> values, int firstParameter)
        {
            text.Append('(');
            left.Write(dialect, alias, text, values, firstParameter);
            text.Append(connective);
            right.Write(dialect, alias, text, values, firstParameter);
            text.Append(')');
        }
    }

    private sealed class NotNode(SqlPredicate<T> inner) : SqlPredicate<T>
    {
        private protected override void Write(SqlDialect dialect, string alias, StringBuilder text, List<(SqlParamKind Kind, object? Value)> values, int firstParameter)
        {
            text.Append("(NOT ");
            inner.Write(dialect, alias, text, values, firstParameter);
            text.Append(')');
        }
    }

    private sealed class LeafNode(SqlCompiledPredicate fragment, object?[] leafValues) : SqlPredicate<T>
    {
        private protected override void Write(SqlDialect dialect, string alias, StringBuilder text, List<(SqlParamKind Kind, object? Value)> values, int firstParameter)
        {
            var source = fragment.Text(dialect);
            if (source.Length == 0)
                throw new NotSupportedException($"A compiled predicate of {typeof(T).Name} has no form on {dialect}.");
            if (alias != "t")
                source = source.Replace("t.\"", alias + ".\"", StringComparison.Ordinal).Replace("t.[", alias + ".[", StringComparison.Ordinal);
            // Parenthesised like every node: a leaf is a whole predicate ("a AND b", "a OR b"), and under a NOT or beside an AND its own
            // connectives would otherwise bind to the neighbours.
            text.Append('(');
            SqlValueTokens.Write(source, dialect, fragment.Kinds, leafValues, text, values, firstParameter);
            text.Append(')');
        }
    }
}
