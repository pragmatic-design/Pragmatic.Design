using System.Globalization;
using Pragmatic.Persistence.Entity;

namespace Pragmatic.Persistence.Auditing;

/// <summary>
///     The members one write of an <c>[Audited]</c> entity changed, as every store's writer records them: for an insert the values set, for an
///     update the members whose value differs, for a delete the values removed.
/// </summary>
/// <remarks>
///     Values are compared and kept in their invariant text, so a decimal, a date or an enum reads the same whichever store wrote it and whatever
///     culture the request had. A member declared <see cref="AuditValue.ChangedOnly" /> keeps no value, and inside
///     <see cref="AuditHistoryScope.Erasing" /> a personal member keeps none either: it is recorded as redacted.
/// </remarks>
public static class AuditMemberChanges
{
    /// <summary>The members <paramref name="entity" />'s write changed.</summary>
    /// <param name="entity">The entity written.</param>
    /// <param name="original">
    ///     Its members' values before the write, in the order of <see cref="IAuditedEntity.AuditMembers" />; null for an insert. For a delete, the
    ///     values it held.
    /// </param>
    /// <param name="deleted">Whether the write removed the row: the values are the old ones, and nothing replaces them.</param>
    public static IReadOnlyList<AuditMemberChange> Of(IAuditedEntity entity, object?[]? original, bool deleted)
    {
        Ensure.Ensure.ThrowIfNull(entity);
        var members = entity.AuditMembers;
        if (members.Count == 0)
            return [];

        var current = entity.AuditValues();
        var erasing = AuditHistoryScope.IsErasing;
        var changes = new List<AuditMemberChange>();
        for (var i = 0; i < members.Count; i++)
        {
            var beforeValue = original?[i];
            var afterValue = deleted ? null : current[i];
            // Equal values first: a decimal the database gives back as 5.00 is the 5 the entity holds, and their texts differ.
            if (Equals(beforeValue, afterValue))
                continue;

            var before = Text(beforeValue);
            var after = Text(afterValue);
            if (string.Equals(before, after, StringComparison.Ordinal))
                continue;

            var member = members[i];
            var recorded = erasing && member.PersonalData ? AuditRecorded.Redacted
                : member.Value == AuditValue.ChangedOnly ? AuditRecorded.ChangedOnly
                : AuditRecorded.Values;
            changes.Add(recorded == AuditRecorded.Values
                ? new AuditMemberChange(member.Name, recorded, member.PersonalData, before, after)
                : new AuditMemberChange(member.Name, recorded, member.PersonalData, null, null));
        }

        return changes;
    }

    /// <summary>A member's value in the invariant text the history keeps; null for no value.</summary>
    public static string? Text(object? value) => value switch
    {
        null => null,
        string text => text,
        bool flag => flag ? "true" : "false",
        DateTime instant => instant.ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset instant => instant.ToString("O", CultureInfo.InvariantCulture),
        DateOnly day => day.ToString("O", CultureInfo.InvariantCulture),
        TimeOnly time => time.ToString("O", CultureInfo.InvariantCulture),
        Enum member => member.ToString(),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };
}
