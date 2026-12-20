namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     A member an entity offers to report queries (<see cref="ReportableAttribute" />), as the generated catalog describes it. The typed
///     reads are on <see cref="ReportField{TEntity}" />.
/// </summary>
public abstract class ReportField
{
    private protected ReportField(string name, ReportFieldKind kind, string? readPermission)
    {
        Ensure.Ensure.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        Kind = kind;
        ReadPermission = string.IsNullOrEmpty(readPermission) ? null : readPermission;
    }

    /// <summary>The name a query uses.</summary>
    public string Name { get; }

    /// <summary>What the member holds.</summary>
    public ReportFieldKind Kind { get; }

    /// <summary>The permission a caller needs to name it; null when none beyond editing or running queries.</summary>
    public string? ReadPermission { get; }

    /// <summary>For an enum, its name for a number; null otherwise.</summary>
    public Func<long, string>? EnumName { get; init; }

    /// <summary>
    ///     The member's path on the entity, <c>Member</c> or <c>Reference.Member</c>: what the documents engine names the field it groups and
    ///     filters on, where EF Core and the Sql engine read the field's expressions instead.
    /// </summary>
    public string Path { get; init; } = "";

    /// <summary>Whether the member is a number that sums and averages.</summary>
    public bool IsNumber => Kind is ReportFieldKind.Integer or ReportFieldKind.Decimal;
}
