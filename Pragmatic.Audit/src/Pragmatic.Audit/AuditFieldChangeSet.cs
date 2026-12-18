using System.Security.Cryptography;
using System.Text;

namespace Pragmatic.Audit;

/// <summary>Ties one write's member changes to the entry that records the write.</summary>
public static class AuditFieldChangeSet
{
    /// <summary>
    ///     Gives <paramref name="changes" /> what they share with <paramref name="entry" /> (instant, tenant, target, operation, actors), and gives
    ///     the entry the
    ///     hash of the changes as its <see cref="AuditEntry.ValueHash" />, which each change repeats: the link between the two.
    /// </summary>
    /// <remarks>
    ///     The hash covers a key drawn for this write before the changes, so two writes that changed the same members to the same values still
    ///     link to their own entry. The key is the first change's <see cref="AuditFieldChange.Id" />, kept with the values: whoever holds a
    ///     candidate for them can still check it against the sealed entry, as <see cref="AuditValueHash" /> promises.
    /// </remarks>
    /// <returns><paramref name="changes" />, filled; empty when there is none, and then the entry keeps no hash.</returns>
    public static IReadOnlyList<AuditFieldChange> Attach(AuditEntry entry, IReadOnlyList<AuditFieldChange> changes)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(changes);
        if (changes.Count == 0)
            return changes;

        foreach (var change in changes)
        {
            if (change.Id == Guid.Empty)
                change.Id = Guid.CreateVersion7();
        }

        var hash = Hash(changes[0].Id, changes);
        entry.ValueHash = hash;
        foreach (var change in changes)
        {
            change.ValueHash = hash;
            change.OccurredAt = entry.OccurredAt;
            change.TenantId = entry.TenantId;
            change.TargetType = entry.TargetType ?? "";
            change.TargetId = entry.TargetId ?? "";
            change.Operation = entry.Operation;
            change.ActorRef = entry.ActorRef;
            change.OnBehalfOfRef = entry.OnBehalfOfRef;
        }

        return changes;
    }

    /// <summary>SHA-256 of <paramref name="key" /> and each change's member, kind and values, in order.</summary>
    public static byte[] Hash(Guid key, IEnumerable<AuditFieldChange> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var text = new StringBuilder(key.ToString("N"));
        foreach (var change in changes)
        {
            // Unit and record separators: a value holding either cannot be told apart from the next field, and no member text holds them.
            text.Append('\u001e').Append(change.Member)
                .Append('\u001f').Append(change.Recorded)
                .Append('\u001f').Append(change.OldValue is null ? "\0" : change.OldValue)
                .Append('\u001f').Append(change.NewValue is null ? "\0" : change.NewValue);
        }

        return SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()));
    }
}
