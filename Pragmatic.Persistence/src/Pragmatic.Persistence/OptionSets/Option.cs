using Pragmatic.Internationalization.Types;

namespace Pragmatic.Persistence.OptionSets;

/// <summary>
///     One value a member may hold, chosen from a list: the key that is stored and sent, the label a user reads in each
///     language, and whether it may still be chosen. The same shape whatever the list comes from: an enum marked
///     <see cref="OptionSetAttribute" />, a lookup table, or a list a tenant edits.
/// </summary>
/// <param name="Key">What the column holds and the wire carries; stable across renames and reorderings.</param>
/// <param name="Label">The label, per language.</param>
/// <param name="Active">False for an option kept for the rows that hold it, which a write may no longer choose.</param>
public sealed record Option(string Key, LocalizedString Label, bool Active);
