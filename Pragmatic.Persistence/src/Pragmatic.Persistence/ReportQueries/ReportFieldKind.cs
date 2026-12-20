namespace Pragmatic.Persistence.ReportQueries;

/// <summary>What a reportable member holds, which decides how it is grouped, aggregated and compared.</summary>
public enum ReportFieldKind
{
    /// <summary>A string.</summary>
    Text,

    /// <summary>An integer (<c>int</c>, <c>long</c>, <c>short</c>, <c>byte</c>).</summary>
    Integer,

    /// <summary>A number that is not an integer (<c>decimal</c>, <c>double</c>, <c>float</c>).</summary>
    Decimal,

    /// <summary>A date (<c>DateTime</c>, <c>DateTimeOffset</c>, <c>DateOnly</c>): grouped by a bucket, never by its value.</summary>
    Date,

    /// <summary>A boolean.</summary>
    Boolean,

    /// <summary>A <c>Guid</c>.</summary>
    Identifier,

    /// <summary>An enum: grouped by its number, answered by its name.</summary>
    Enum,
}
