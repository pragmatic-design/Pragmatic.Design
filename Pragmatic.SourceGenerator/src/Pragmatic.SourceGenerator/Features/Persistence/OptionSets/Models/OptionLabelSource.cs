using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

/// <summary>
///     Where the label of the option an entity's member holds comes from (#1134): an enum marked <c>[OptionSet]</c>, whose labels the
///     generated <c>{Enum}Options</c> carries, or a table, read by the key the member holds: the boundary's option table for a member
///     marked <c>[TenantOptions]</c>, the lookup's own rows for a foreign key to a <c>[Lookup(Label = …)]</c>.
/// </summary>
/// <param name="Member">The entity's member that holds the key.</param>
/// <param name="OptionsClass">An enum's <c>{Enum}Options</c>, with <c>global::</c>; null for a table.</param>
/// <param name="EnumType">The enum, with <c>global::</c>; null for a table.</param>
/// <param name="EnumMembers">The enum's members, by name; empty for a table.</param>
/// <param name="Table">The table's entity, its metadata name (no <c>global::</c>); null for an enum.</param>
/// <param name="Set">The option set a <c>[TenantOptions]</c> member names (a row of the option table is the set's); null otherwise.</param>
/// <param name="TableKey">The table's member the key is compared with: <c>Key</c>, or a lookup's <c>PersistenceId</c>.</param>
/// <param name="TableLabel">The table's member that holds the label.</param>
/// <param name="Localized">True when the table's label is a <c>LocalizedString</c>, read in a language; false for a <c>string</c>.</param>
internal sealed record OptionLabelSource(
    string Member,
    string? OptionsClass,
    string? EnumType,
    EquatableArray<string> EnumMembers,
    string? Table,
    string? Set,
    string? TableKey,
    string? TableLabel,
    bool Localized)
{
    /// <summary>True when the label is an enum's, false when it is read from a table or is the row's own text.</summary>
    public bool IsEnum => OptionsClass is not null;

    /// <summary>
    ///     True when the "label" is the row's own <c>LocalizedString</c> member (a <c>[HasDisplayName]</c> name, #1136): a query's sort or filter
    ///     by label reads it in the caller's language, as it reads a table's localized label, with no other table involved.
    /// </summary>
    public bool IsOwnText => OptionsClass is null && Table is null;
}
