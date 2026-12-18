using Pragmatic.Internationalization.Types;

namespace Pragmatic.Persistence.CustomFields;

/// <summary>
///     One field of an entity type, as a save judges a value against it and a read decides who sees it: a row of the boundary's definitions
///     table, read by whichever engine stores the table.
/// </summary>
/// <remarks>
///     Not the table's class: EF Core maps one deriving from <see cref="CustomFieldDefinitionBase" />, the Sql engine one that declares the same
///     members itself. The boundary's generated source builds this from either, in one place.
/// </remarks>
/// <param name="FieldId">The key of the value in the entity's column.</param>
/// <param name="Kind">What the field holds.</param>
/// <param name="Label">The label a user reads, per language.</param>
/// <param name="Required">Whether a row must hold a value.</param>
/// <param name="Options">A choice's own options; empty when it chooses from <paramref name="OptionSet" />.</param>
/// <param name="OptionSet">The boundary's option set a choice chooses from, when it has no options of its own.</param>
/// <param name="Order">The field's place among the entity's fields, ascending.</param>
/// <param name="ReadPermission">The permission a caller needs to read the value; null for whoever reads the entity.</param>
/// <param name="WritePermission">The permission a caller needs to change the value; null for whoever writes the entity.</param>
public sealed record CustomFieldDefinition(
    string FieldId,
    CustomFieldKind Kind,
    LocalizedString Label,
    bool Required,
    CustomFieldOptions Options,
    string? OptionSet,
    int Order,
    string? ReadPermission,
    string? WritePermission);
