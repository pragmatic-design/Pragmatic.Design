using Pragmatic.Persistence.CustomFields;

namespace Showcase.Catalog.Dtos;

// A part of its own for the same reason as Property.CustomFields.cs: the documents variant leaves it out (PRAG3115).
public partial class PropertySummaryDto
{
    /// <summary>
    /// The property's custom field values the caller may read; a field it may not read is absent. Settable, because the read sets the caller's
    /// part after the row is read (PRAG0751).
    /// </summary>
    public CustomFieldValues CustomFields { get; set; } = new();
}
