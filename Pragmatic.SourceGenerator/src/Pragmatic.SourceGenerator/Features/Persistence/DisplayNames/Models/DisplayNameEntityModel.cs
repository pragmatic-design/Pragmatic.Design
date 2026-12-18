using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;

/// <summary>
///     A <c>[HasDisplayName]</c> entity as the statements read it: its table and columns, the tokens its patterns may name, and the pattern table
///     of its boundary. The generator's copy of <c>SqlDisplayNameMap</c>, without the convention, which the output step applies.
/// </summary>
/// <param name="FullTypeName">The entity, fully qualified without <c>global::</c>.</param>
/// <param name="EntityType">The pattern table's <c>EntityType</c> for the entity: its short name.</param>
/// <param name="IsTenantScoped">The entity is <c>ITenantEntity</c>.</param>
/// <param name="Table">The entity's table.</param>
/// <param name="Key">The entity's key column.</param>
/// <param name="Name">The <c>DisplayName</c> column.</param>
/// <param name="Tenant">The tenant column; null for an entity of no tenant.</param>
/// <param name="Category">The <c>[ClassifiedBy]</c> column; null without one.</param>
/// <param name="CustomFields">The custom fields column; null without <c>[HasCustomFields]</c>.</param>
/// <param name="DefaultParts">The attribute's pattern as parts JSON; null without one.</param>
/// <param name="Tokens">The tokens a pattern may name.</param>
/// <param name="PatternTable">The boundary's pattern table.</param>
/// <param name="Problems">What is wrong with the declaration; nothing is generated for the entity when this is not empty.</param>
internal sealed record DisplayNameEntityModel(
    string FullTypeName,
    string EntityType,
    bool IsTenantScoped,
    DisplayNameColumn Table,
    DisplayNameColumn Key,
    DisplayNameColumn Name,
    DisplayNameColumn? Tenant,
    DisplayNameColumn? Category,
    DisplayNameColumn? CustomFields,
    string? DefaultParts,
    EquatableArray<DisplayNameTokenModel> Tokens,
    DisplayNameTableModel PatternTable,
    EquatableArray<DisplayNameProblem> Problems);
