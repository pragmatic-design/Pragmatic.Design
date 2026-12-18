using Pragmatic.Result;

namespace Pragmatic.Persistence.Associations;

/// <summary>
///     A save refused by an association (<see cref="AssociatesAttribute{TParent, TChild}" />): a link that cannot be written, or a delete its links
///     refuse. Raised at save time by every engine, inside a <c>PersistenceRuleViolationException</c>, before anything is written.
/// </summary>
/// <remarks>A record the caller cannot see is reported as one that does not exist: the refusal tells nothing about rows outside its filters.</remarks>
public sealed record AssociationError : Error
{
    /// <inheritdoc />
    public override string Code => "ASSOCIATION_REFUSED";

    /// <inheritdoc />
    public override int StatusCode => Reason switch
    {
        AssociationRefusal.PairNotDeclared => 422,
        AssociationRefusal.RecordNotFound => 404,
        _ => 409,
    };

    /// <inheritdoc />
    public override string Title => Reason switch
    {
        AssociationRefusal.PairNotDeclared => "The association does not link these types",
        AssociationRefusal.RecordNotFound => "A linked record was not found",
        AssociationRefusal.RecordFrozen => "A linked record is frozen",
        AssociationRefusal.Overlapping => "The link overlaps another of the same records and role",
        _ => "The record still has links",
    };

    /// <summary>Why the save was refused.</summary>
    public required AssociationRefusal Reason { get; init; }

    /// <summary>The association entity's type.</summary>
    public required string AssociationType { get; init; }

    /// <summary>The type of the record the refusal is about: a side of the link, or the deleted record.</summary>
    public required string RecordType { get; init; }

    /// <summary>That record's key, as text; empty for an undeclared pair.</summary>
    public required string RecordId { get; init; }

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object>? Parameters => new Dictionary<string, object>
    {
        ["reason"] = Reason.ToString(),
        ["associationType"] = AssociationType,
        ["recordType"] = RecordType,
        ["recordId"] = RecordId,
    };

    /// <inheritdoc />
    public override void WriteExtensions(IDictionary<string, object?> extensions)
    {
        extensions["reason"] = Reason.ToString();
        extensions["associationType"] = AssociationType;
        extensions["recordType"] = RecordType;
        extensions["recordId"] = RecordId;
    }
}
