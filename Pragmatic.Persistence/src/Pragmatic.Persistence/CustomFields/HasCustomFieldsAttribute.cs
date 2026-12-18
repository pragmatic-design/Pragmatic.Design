namespace Pragmatic.Persistence.CustomFields;

/// <summary>
///     On an entity: it carries fields an administrator defines at runtime, per tenant, without a schema change. The values live in one JSON
///     column of the entity (<see cref="IHasCustomFields.CustomFields" />), keyed by the field's id; what each field holds comes from its
///     definition.
/// </summary>
/// <remarks>
///     <para>
///         The generator writes, once per boundary, the definitions table <c>{Boundary}CustomFieldDefinition</c>
///         (<see cref="CustomFieldDefinitionBase" />), keyed by tenant, entity type and field id; on the entity, the <c>CustomFields</c>
///         member and its column.
///     </para>
///     <para>
///         <b>Every save is judged</b> (<see cref="CustomFieldWriteJudge" />), whatever wrote the row: an unknown field, a value of the wrong
///         kind, a missing required field, an option outside its set or inactive, and a field the caller may not write are refused before
///         anything is written.
///     </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class HasCustomFieldsAttribute : Attribute;
