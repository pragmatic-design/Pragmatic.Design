using Pragmatic.Persistence.Expressions;

namespace Pragmatic.Persistence.Query;

/// <summary>One key of an <see cref="Ordering{T}" />: the entity's member it sorts by, and its direction.</summary>
/// <param name="Member">The member's path on the entity, as the generator wrote it (<c>StarRating</c>).</param>
/// <param name="Descending">True for a descending key.</param>
public readonly record struct OrderingKey(string Member, bool Descending)
{
    /// <summary>
    ///     The key of the JSON column <see cref="Member" /> the rows are ordered by, known only at runtime (a custom field's id, #1135); null when
    ///     the key is the member itself.
    /// </summary>
    public string? JsonKey { get; init; }

    /// <summary>How the value at <see cref="JsonKey" /> is read and compared.</summary>
    public JsonKeyKind JsonKind { get; init; }
}
