using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;
using Pragmatic.SourceGenerator.Features.Traits.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

/// <summary>
///     The members of <c>TenantOptionBase</c>, as the option table an engine persists declares them itself: the same names EF Core maps, so
///     the generated operations read them whichever engine stores the rows.
/// </summary>
internal static class TenantOptionColumns
{
    /// <summary>The longest key the table's column holds.</summary>
    public const int MaxKeyLength = 64;

    /// <summary>The tenant's column, declared where the table is tenant-scoped.</summary>
    public static TraitColumnModel Tenant => new("TenantId", "string", "\"\"", null, true);

    /// <summary>The columns of every option table, the tenant's aside.</summary>
    public static EquatableArray<TraitColumnModel> Columns() =>
    [
        new("Set", "string", "\"\"", TenantOptionMemberModel.MaxSetLength, true),
        new("Key", "string", "\"\"", MaxKeyLength, true),
        new("Label", "global::Pragmatic.Internationalization.Types.LocalizedString", "new()", null, false),
        new("Active", "bool", "true", null, false),
        new("Order", "int", null, null, false),
    ];
}
