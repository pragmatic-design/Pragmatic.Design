using System.Linq.Expressions;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>A group of a checked query: the member, its bucket, the read it groups by and the key slot that read fills.</summary>
/// <param name="Field">The member.</param>
/// <param name="Bucket"><c>year</c>, <c>month</c>, <c>day</c> for a date; null otherwise.</param>
/// <param name="Read">The read, typed to <paramref name="Slot" />'s type.</param>
/// <param name="Slot">The slot of <see cref="Pragmatic.Persistence.Expressions.ReportKey" />: <c>T</c>, <c>L</c>, <c>D</c>, <c>B</c>, <c>G</c>.</param>
public sealed record ReportGroupPart<TEntity>(ReportField<TEntity> Field, string? Bucket, LambdaExpression Read, char Slot);
