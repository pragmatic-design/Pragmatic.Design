using Pragmatic.Internationalization.Providers;

namespace Pragmatic.Persistence.OptionSets;

/// <summary>
///     An option set the generator knows at compile time: the conversions between a value and its key, and the options
///     with their labels. Implemented by the <c>{Enum}Options</c> class the generator writes for an enum marked
///     <see cref="OptionSetAttribute" />; the storage converters and the write checks call it, with no lookup at runtime.
/// </summary>
/// <typeparam name="TValue">The type a member holds.</typeparam>
public interface IOptionSet<TValue>
{
    /// <summary>The stored key of a value. Throws for a value the set does not declare.</summary>
    static abstract string ToKey(TValue value);

    /// <summary>The value a key names, or false for a key the set does not declare (inactive ones included).</summary>
    static abstract bool TryFromKey(string key, out TValue value);

    /// <summary>True for a declared value a write may choose; false for an inactive one or one the set does not declare.</summary>
    static abstract bool IsActive(TValue value);

    /// <summary>Every option, in declaration order, each label in the cultures given, from the translations the provider holds.</summary>
    static abstract IReadOnlyList<Option> Describe(ILocalizationProvider provider, IReadOnlyList<string> cultures);
}
