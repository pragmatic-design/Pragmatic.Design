namespace Pragmatic.Persistence.OptionSets;

/// <summary>
///     On an enum: its values are an option set. Each value has a stable key, stored in the column and carried on the
///     wire instead of the number, so reordering or renumbering the values leaves the rows readable; a label per
///     language, from the translation key <c>{prefix}.{key}</c>; and an active flag a write checks.
/// </summary>
/// <remarks>
///     The generator writes <c>{Enum}Options</c> next to the enum, implementing <see cref="IOptionSet{TValue}" />. A value's
///     key is its name in camelCase unless <see cref="OptionAttribute" /> names it: give the old key there before renaming a
///     value, or the rows written with it no longer read. An enum without this attribute is stored as its number.
/// </remarks>
[AttributeUsage(AttributeTargets.Enum, Inherited = false)]
public sealed class OptionSetAttribute : Attribute;
