namespace Pragmatic.Persistence.Auditing;

/// <summary>
///     Replaces the values of a subject's personal members in the history, for an erasure: the trail's entries stay as they were, sealed and
///     verifiable, and the values kept beside them go.
/// </summary>
/// <remarks>Implemented by each store's trail; called by the generated erasure step of an <c>[Audited]</c> entity before it erases the rows.</remarks>
[global::Pragmatic.Composition.Attributes.ProvidedByHost(global::Pragmatic.Composition.Attributes.Lifetime.Scoped)]
public interface IAuditHistoryEraser
{
    /// <summary>
    ///     Redacts the changes of <paramref name="members" /> of the <paramref name="targetType" /> records <paramref name="targetIds" />: their
    ///     values are cleared and they read as redacted. Returns how many changes it redacted; running it again redacts none.
    /// </summary>
    Task<int> RedactAsync(string targetType, IReadOnlyCollection<string> targetIds, IReadOnlyCollection<string> members, CancellationToken ct = default);
}
