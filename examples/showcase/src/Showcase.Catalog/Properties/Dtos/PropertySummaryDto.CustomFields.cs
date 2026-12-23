using Pragmatic.Persistence.CustomFields;

namespace Showcase.Catalog.Dtos;

// A part of its own, as Property.CustomFields.cs is: the custom fields feature in one place.
public partial class PropertySummaryDto
{
    /// <summary>
    /// The property's custom field values the caller may read; a field it may not read is absent. Settable, because the read sets the caller's
    /// part after the row is read (PRAG0751).
    /// </summary>
    public CustomFieldValues CustomFields { get; set; } = new();
}
