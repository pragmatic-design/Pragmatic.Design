using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Traits.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Transforms;

/// <summary>
///     The members of <c>DisplayNamePatternBase</c>, as the pattern table an engine persists declares them itself: the same names EF Core maps, so
///     the statements read the same columns whichever engine stores the rows.
/// </summary>
internal static class DisplayNamePatternColumns
{
    /// <summary>The longest entity type name the table's column holds.</summary>
    public const int MaxEntityTypeLength = 128;

    /// <summary>The longest category: a key's text, a code.</summary>
    public const int MaxCategoryLength = 128;

    /// <summary>The longest language, as a culture name is bounded.</summary>
    public const int MaxLanguageLength = 35;

    /// <summary>The longest parts JSON: a pattern of at most <c>DisplayNamePatterns.MaxLength</c> characters, each escaped at worst.</summary>
    public const int MaxPartsLength = 4000;

    /// <summary>The tenant's column, declared where the table is tenant-scoped.</summary>
    public static TraitColumnModel Tenant => new("TenantId", "string", "\"\"", null, true);

    /// <summary>The columns of every pattern table, the tenant's aside.</summary>
    public static EquatableArray<TraitColumnModel> Columns() =>
    [
        new("EntityType", "string", "\"\"", MaxEntityTypeLength, true),
        new("Category", "string?", null, MaxCategoryLength, false),
        new("Language", "string", "\"\"", MaxLanguageLength, true),
        new("Parts", "string", "\"\"", MaxPartsLength, true),
    ];
}
