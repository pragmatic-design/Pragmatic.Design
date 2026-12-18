using Pragmatic.Persistence.Auditing;
using Pragmatic.Specification;

namespace Pragmatic.Audit.Engines.Sql;

/// <summary>The history's filters on the Sql engine, one per field of <see cref="AuditHistoryQuery" />: what is not asked for is not filtered.</summary>
public static partial class AuditFieldChangeRowSpecifications
{
    public static Specification<AuditFieldChangeRow> OfRecord(string targetType, string targetId)
        => Spec<AuditFieldChangeRow>.Where(c => c.TargetType == targetType && c.TargetId == targetId);

    public static Specification<AuditFieldChangeRow> OfMember(string member) => Spec<AuditFieldChangeRow>.Where(c => c.Member == member);

    public static Specification<AuditFieldChangeRow> From(long ticks) => Spec<AuditFieldChangeRow>.Where(c => c.OccurredAt >= ticks);

    public static Specification<AuditFieldChangeRow> Until(long ticks) => Spec<AuditFieldChangeRow>.Where(c => c.OccurredAt < ticks);

    /// <summary>The changes of <paramref name="targetType" /> <paramref name="targetId" /> <paramref name="asked" /> selects.</summary>
    public static Specification<AuditFieldChangeRow> Of(string targetType, string targetId, AuditHistoryQuery asked)
    {
        ArgumentNullException.ThrowIfNull(asked);
        return OfRecord(targetType, targetId)
            .AndIf(asked.Member is { Length: > 0 }, () => OfMember(asked.Member!))
            .AndIf(asked.From is not null, () => From(asked.From!.Value.UtcTicks))
            .AndIf(asked.Until is not null, () => Until(asked.Until!.Value.UtcTicks));
    }
}
