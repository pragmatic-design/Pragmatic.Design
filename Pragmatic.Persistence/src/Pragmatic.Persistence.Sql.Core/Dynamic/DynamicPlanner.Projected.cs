using System.Linq.Expressions;
using Pragmatic.Persistence.Sql.Planning;

namespace Pragmatic.Persistence.Sql.Dynamic;

/// <summary>
///     A Where or an ordering after an anonymous Select, as the generator renders it: the projection is the row from there on, and each member a later
///     lambda reads is the expression the Select gave it, translated on the entity's row in the same statement.
/// </summary>
internal static partial class DynamicPlanner
{
    /// <summary>The anonymous Select a later Where or ordering reads through: the entity's map, and the Select's lambda over the entity's row.</summary>
    private sealed class ProjectedRow(SqlEntityMap map, LambdaExpression select)
    {
        /// <summary>A lambda over the projection as a predicate or a column on the entity's row.</summary>
        public string Translate(LambdaExpression lambda, bool predicate, SqlDialect dialect, List<object?> values, List<SqlParamKind> kinds, List<string> joins, SqlCapture capture, HashSet<string>? innerAliases)
        {
            var body = new ResultMembers(lambda.Parameters[0], select.Body).Visit(lambda.Body);
            var translator = new ExpressionTranslator(map, select.Parameters[0], dialect, values, kinds, joins, capture, innerAliases);
            return predicate ? translator.Predicate(body) : translator.Column(body);
        }
    }

    /// <summary>The Select's lambda when a later Where or ordering may read its members: an anonymous type, whose constructor names the member each argument fills.</summary>
    private static ProjectedRow? Reopenable(SqlEntityMap map, LambdaExpression select)
        => select.Body is NewExpression { Members.Count: > 0 } ? new ProjectedRow(map, select) : null;
}
