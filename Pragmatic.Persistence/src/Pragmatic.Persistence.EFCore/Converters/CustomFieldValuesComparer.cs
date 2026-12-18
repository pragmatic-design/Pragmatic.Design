using Microsoft.EntityFrameworkCore.ChangeTracking;
using Pragmatic.Persistence.CustomFields;

namespace Pragmatic.Persistence.EFCore.Converters;

/// <summary>
///     How the change tracker sees a change to a row's custom field values: by content, on a snapshot. The values are a mutable object, and
///     without this a <c>Set</c> on the tracked instance would leave the original equal to the current one, so nothing would be saved and the
///     save's judge would see no change.
/// </summary>
public sealed class CustomFieldValuesComparer : ValueComparer<CustomFieldValues>
{
    /// <summary>Creates the comparer.</summary>
    public CustomFieldValuesComparer()
        : base((left, right) => left == null ? right == null : left.Equals(right),values => values.GetHashCode(), values => values.Clone())
    {
    }
}
