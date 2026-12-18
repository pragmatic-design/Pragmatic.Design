using Pragmatic.Persistence.Auditing;
using Pragmatic.Specification;

namespace Pragmatic.Audit.Engines.Documents;

/// <summary>The history's filters on the documents engine, one per field of <see cref="AuditHistoryQuery" />: what is not asked for is not filtered.</summary>
public static partial class AuditFieldChangeDocumentSpecifications
{
    public static Specification<AuditFieldChangeDocument> OfRecord(string targetType, string targetId)
        => Spec<AuditFieldChangeDocument>.Where(c => c.TargetType == targetType && c.TargetId == targetId);

    public static Specification<AuditFieldChangeDocument> OfMember(string member) => Spec<AuditFieldChangeDocument>.Where(c => c.Member == member);

    public static Specification<AuditFieldChangeDocument> From(long ticks) => Spec<AuditFieldChangeDocument>.Where(c => c.OccurredAt >= ticks);

    public static Specification<AuditFieldChangeDocument> Until(long ticks) => Spec<AuditFieldChangeDocument>.Where(c => c.OccurredAt < ticks);

    /// <summary>The changes of <paramref name="targetType" /> <paramref name="targetId" /> <paramref name="asked" /> selects.</summary>
    public static Specification<AuditFieldChangeDocument> Of(string targetType, string targetId, AuditHistoryQuery asked)
    {
        ArgumentNullException.ThrowIfNull(asked);
        return OfRecord(targetType, targetId)
            .AndIf(asked.Member is { Length: > 0 }, () => OfMember(asked.Member!))
            .AndIf(asked.From is not null, () => From(asked.From!.Value.UtcTicks))
            .AndIf(asked.Until is not null, () => Until(asked.Until!.Value.UtcTicks));
    }
}
