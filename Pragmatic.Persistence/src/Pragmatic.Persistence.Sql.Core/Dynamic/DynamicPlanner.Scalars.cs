using System.Data.Common;

namespace Pragmatic.Persistence.Sql.Dynamic;

/// <summary>
///     A runtime Select of a computed scalar (a JSON key's value, a catalog function): the translator renders the expression, and the value is
///     read with the reader the generator uses for a member of that type. A NULL read into a non-nullable value type is refused, as the
///     in-memory getter would throw on a missing key: project into the nullable type to read it.
/// </summary>
internal static partial class DynamicPlanner
{
    /// <summary>The reader of a scalar of <typeparamref name="TResult" /> at ordinal 0; null for a type that is not a scalar the engine reads (a DTO).</summary>
    private static Func<DbDataReader, SqlDialect, TResult>? ScalarReader<TResult>()
    {
        var type = Nullable.GetUnderlyingType(typeof(TResult)) ?? typeof(TResult);
        Func<DbDataReader, SqlDialect, object>? read =
            type == typeof(string) ? static (r, _) => r.GetString(0)
            : type == typeof(int) ? static (r, _) => SqlValue.Int32(r, 0)
            : type == typeof(long) ? static (r, _) => SqlValue.Int64(r, 0)
            : type == typeof(decimal) ? static (r, d) => SqlValue.Decimal(r, 0, d)
            : type == typeof(double) ? static (r, _) => SqlValue.Double(r, 0)
            : type == typeof(bool) ? static (r, d) => SqlValue.Boolean(r, 0, d)
            : type == typeof(DateTime) ? static (r, d) => SqlValue.DateTime(r, 0, d)
            : type == typeof(DateTimeOffset) ? static (r, d) => SqlValue.DateTimeOffset(r, 0, d)
            : type == typeof(Guid) ? static (r, d) => SqlValue.Guid(r, 0, d)
            : null;
        if (read is null)
            return null;
        var nullable = default(TResult) is null;
        return (r, d) =>
        {
            if (!r.IsDBNull(0))
                return (TResult)read(r, d);
            return nullable ? default! : throw new InvalidOperationException($"The projected value is NULL (a JSON key the row does not hold, or a NULL column): {typeof(TResult).Name} cannot hold it; project into {typeof(TResult).Name}? instead.");
        };
    }
}
