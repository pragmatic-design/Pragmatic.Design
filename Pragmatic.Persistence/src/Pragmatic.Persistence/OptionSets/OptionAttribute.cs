namespace Pragmatic.Persistence.OptionSets;

/// <summary>
///     On a value of an enum marked <see cref="OptionSetAttribute" />: its key, when it is not the name in camelCase, and
///     whether it may still be chosen.
/// </summary>
/// <param name="key">The stored key; null keeps the default, the name in camelCase.</param>
[AttributeUsage(AttributeTargets.Field, Inherited = false)]
public sealed class OptionAttribute(string? key = null) : Attribute
{
    /// <summary>The stored key, or null for the name in camelCase.</summary>
    public string? Key { get; } = key;

    /// <summary>False keeps the value readable on the rows that hold it and refuses it on a write. Default true.</summary>
    public bool Active { get; init; } = true;
}
