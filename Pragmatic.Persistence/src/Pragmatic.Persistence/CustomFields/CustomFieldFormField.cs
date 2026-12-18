using Pragmatic.Internationalization.Types;

namespace Pragmatic.Persistence.CustomFields;

/// <summary>A field as a form shows it to one caller: what to render, and whether the caller may change it.</summary>
/// <param name="FieldId">The key of the value in the row's <c>CustomFields</c>.</param>
/// <param name="Kind">What the value is.</param>
/// <param name="Label">What a user reads, in every culture the tenant wrote.</param>
/// <param name="Required">Whether a new row, or a row whose values change, must hold it.</param>
/// <param name="Options">A choice's own options, the inactive ones left out; empty for every other kind and for a choice from an option set.</param>
/// <param name="OptionSet">The option set a choice draws from, listed by the boundary's options endpoint; null otherwise.</param>
/// <param name="Writable">Whether the caller may add, change or remove the value.</param>
public sealed record CustomFieldFormField(
    string FieldId,
    CustomFieldKind Kind,
    LocalizedString Label,
    bool Required,
    CustomFieldOptions Options,
    string? OptionSet,
    bool Writable);
