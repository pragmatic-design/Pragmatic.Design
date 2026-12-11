using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

/// <summary>One value of an enum marked <c>[OptionSet]</c>: its field, its stored key, the translation key of its label, whether a write may choose it.</summary>
internal sealed record OptionSetMemberModel
{
    /// <summary>The enum field (e.g. <c>Draft</c>).</summary>
    public required string Name { get; init; }

    /// <summary>The constant, as text: two fields with the same one are aliases, and a switch on the value takes the first.</summary>
    public required string Value { get; init; }

    /// <summary>The stored key: <c>[Option("…")]</c>, or the name in camelCase.</summary>
    public required string Key { get; init; }

    /// <summary>The translation key of the label: <c>{prefix}.{key}</c>.</summary>
    public required string LabelKey { get; init; }

    /// <summary>False for <c>[Option(Active = false)]</c>.</summary>
    public bool Active { get; init; } = true;

    /// <summary>
    ///     The label in each culture the compilation's translation files give <see cref="LabelKey" />, culture to text; empty until
    ///     <c>OptionSetFeature</c> joins the translations, and when no file translates it.
    /// </summary>
    public EquatableDictionary<string, string> Label { get; init; } = EquatableDictionary<string, string>.Empty;
}
