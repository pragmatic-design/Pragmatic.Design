using Pragmatic.Result;

namespace Pragmatic.Persistence.CustomFields;

/// <summary>
///     A save refused because of a custom field value (<see cref="CustomFieldWriteJudge" />): one code for every reason, the reason and the field
///     named, so a client points at the field without parsing a message.
/// </summary>
/// <remarks>
///     Raised at save time inside a <c>PersistenceRuleViolationException</c>, as the other rules a save enforces are. A field the caller may not
///     write is a <c>403</c>; every other reason is a <c>422</c>.
/// </remarks>
public sealed record CustomFieldError : Error
{
    /// <inheritdoc />
    public override string Code => "CUSTOM_FIELD_REFUSED";

    /// <inheritdoc />
    public override int StatusCode => Reason == CustomFieldRefusal.NotWritable ? 403 : 422;

    /// <inheritdoc />
    public override string Title => "A custom field value was refused";

    /// <summary>The type of the row.</summary>
    public required string EntityType { get; init; }

    /// <summary>The field's id.</summary>
    public required string FieldId { get; init; }

    /// <summary>Why.</summary>
    public required CustomFieldRefusal Reason { get; init; }

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object>? Parameters => new Dictionary<string, object>
    {
        ["entityType"] = EntityType,
        ["fieldId"] = FieldId,
        ["reason"] = Reason.ToString(),
    };

    /// <inheritdoc />
    public override void WriteExtensions(IDictionary<string, object?> extensions)
    {
        extensions["entityType"] = EntityType;
        extensions["fieldId"] = FieldId;
        extensions["reason"] = Reason.ToString();
    }
}
