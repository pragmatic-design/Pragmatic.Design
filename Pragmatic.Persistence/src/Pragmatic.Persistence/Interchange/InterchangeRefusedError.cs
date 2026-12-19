using Pragmatic.Result;

namespace Pragmatic.Persistence.Interchange;

/// <summary>
///     An export or an import refused before any row was read or written: a format the entity does not offer, a file that cannot be read as
///     the format it claims, a selection or a file larger than the declared maximum.
/// </summary>
public sealed record InterchangeRefusedError : Error
{
    /// <inheritdoc />
    public override string Code => "INTERCHANGE_REFUSED";

    /// <inheritdoc />
    public override int StatusCode => 422;

    /// <inheritdoc />
    public override string Title => "The file cannot be exported or imported";

    /// <summary>Why, for a person.</summary>
    public required string Reason { get; init; }

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object>? Parameters => new Dictionary<string, object> { ["reason"] = Reason };

    /// <summary>A format the declaration does not offer.</summary>
    public static InterchangeRefusedError FormatNotOffered(InterchangeFormat format, InterchangeFormat offered)
        => new() { Reason = $"The format {format} is not offered; the formats are {offered}." };

    /// <summary>A selection larger than the declared maximum.</summary>
    public static InterchangeRefusedError TooManyRows(int rows, int maxRows)
        => new() { Reason = $"{rows} rows are selected and at most {maxRows} are written; narrow the filter." };

    /// <summary>A file that is not what its format says, or holds more rows than the maximum.</summary>
    public static InterchangeRefusedError Unreadable(InterchangeFormat format, int maxRows)
        => new() { Reason = $"The file cannot be read as {format}, or holds more than {maxRows} rows." };
}
