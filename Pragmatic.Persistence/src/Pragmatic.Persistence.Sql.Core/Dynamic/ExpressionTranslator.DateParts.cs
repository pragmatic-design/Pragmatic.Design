using System.Linq.Expressions;

namespace Pragmatic.Persistence.Sql.Dynamic;

/// <summary>
///     <c>x.Date.Year</c>, <c>.Month</c> and <c>.Day</c> of a row's date: the catalog's <c>Sql.Year</c>, <c>Sql.Month</c> and <c>Sql.Day</c>, as if
///     written with them. A tree built at run time (a report query's month bucket) reads the date's parts as members, not as catalog calls.
/// </summary>
internal sealed partial class ExpressionTranslator
{
    private static bool IsDatePart(MemberExpression member)
        => member is { Member.Name: "Year" or "Month" or "Day", Expression: { } date }
           && (Nullable.GetUnderlyingType(date.Type) ?? date.Type) is var type
           && (type == typeof(DateTimeOffset) || type == typeof(DateTime));

    private string DatePart(MemberExpression member)
        => SqlCatalog.Find(member.Member.Name, 1)!.Render(_dialect, [Translate(member.Expression!, false)]);
}
