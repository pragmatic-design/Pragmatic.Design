using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Traits.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Transforms;

/// <summary>
///     The members of <c>CustomFieldDefinitionBase</c>, as the definitions table an engine persists declares them itself: the same names EF Core
///     maps, so the generated source reads them whichever engine stores the rows.
/// </summary>
internal static class CustomFieldColumns
{
    /// <summary>The longest entity type name the table's column holds.</summary>
    public const int MaxEntityTypeLength = 128;

    /// <summary>The longest field id, as <c>CustomFieldIds.MaxLength</c> bounds it.</summary>
    public const int MaxFieldIdLength = 64;

    /// <summary>The longest option set name, as the option table's column holds it.</summary>
    public const int MaxOptionSetLength = 64;

    /// <summary>The longest permission a definition names.</summary>
    public const int MaxPermissionLength = 128;

    /// <summary>The tenant's column, declared where the table is tenant-scoped.</summary>
    public static TraitColumnModel Tenant => new("TenantId", "string", "\"\"", null, true);

    /// <summary>The columns of every definitions table, the tenant's aside.</summary>
    public static EquatableArray<TraitColumnModel> Columns() =>
    [
        new("EntityType", "string", "\"\"", MaxEntityTypeLength, true),
        new("FieldId", "string", "\"\"", MaxFieldIdLength, true),
        new("Kind", "global::Pragmatic.Persistence.CustomFields.CustomFieldKind", null, null, false),
        new("Label", "global::Pragmatic.Internationalization.Types.LocalizedString", "new()", null, false),
        new("Required", "bool", null, null, false),
        new("Options", "global::Pragmatic.Persistence.CustomFields.CustomFieldOptions", "new()", null, false),
        new("OptionSet", "string?", null, MaxOptionSetLength, false),
        new("Order", "int", null, null, false),
        new("ReadPermission", "string?", null, MaxPermissionLength, false),
        new("WritePermission", "string?", null, MaxPermissionLength, false),
    ];
}
