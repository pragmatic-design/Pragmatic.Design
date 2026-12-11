using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

/// <summary>A member marked <c>[TenantOptions]</c>, and the table of its boundary that holds its options.</summary>
/// <param name="EntityTypeName">The entity that declares the member.</param>
/// <param name="PropertyName">The member.</param>
/// <param name="Set">The set the attribute names.</param>
/// <param name="IsString">The member is a string, the only type that holds a key.</param>
/// <param name="EntityIsTenantScoped">
///     The entity is <c>ITenantEntity</c>: its rows belong to a tenant, and so must the options it chooses from. The table is tenant-scoped
///     when any of its boundary's members is on such an entity.
/// </param>
/// <param name="Table">The boundary's option table.</param>
/// <param name="Location">The member, for a diagnostic.</param>
internal sealed record TenantOptionMemberModel(
    string EntityTypeName,
    string PropertyName,
    string Set,
    bool IsString,
    bool EntityIsTenantScoped,
    TenantOptionTableModel Table,
    LocationInfo? Location)
{
    /// <summary>The longest set name the table's column holds, as a key.</summary>
    public const int MaxSetLength = 64;

    /// <summary>The set name is one the table can store: 1 to <see cref="MaxSetLength" /> characters.</summary>
    public bool SetIsStorable => Set.Length is > 0 and <= MaxSetLength;
}
