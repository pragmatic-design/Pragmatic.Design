namespace Pragmatic.Persistence.CustomFields;

/// <summary>An entity carrying <see cref="HasCustomFieldsAttribute" />: the generator implements it with the values column.</summary>
public interface IHasCustomFields
{
    /// <summary>The values, keyed by the field's id. Empty, never null, for a row that holds none.</summary>
    CustomFieldValues CustomFields { get; set; }
}
