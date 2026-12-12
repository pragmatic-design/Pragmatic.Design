using System.Collections.Immutable;
using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.I18n.Models;

/// <summary>
///     Every translation the compilation's translation files hold, by full key: culture to text. For a feature that writes a label into
///     generated code, where no localization provider can be asked: an option set's label, read by a projection and by a sort in SQL.
/// </summary>
/// <remarks>
///     Built from the model <c>TranslationKeysTemplate</c> renders, so a key here is a key of the generated <c>T</c> class, and passed through
///     the pipeline to whoever needs it rather than looked up (docs/CONVENTIONS.md, «Decide at compile time», point 3).
/// </remarks>
internal sealed record TranslationCatalog(EquatableDictionary<string, EquatableDictionary<string, string>> Keys)
{
    /// <summary>No translation files: no translations.</summary>
    public static TranslationCatalog Empty { get; } = new(EquatableDictionary<string, EquatableDictionary<string, string>>.Empty);

    /// <summary>The translations of <paramref name="key" />, empty when no file declares it.</summary>
    public EquatableDictionary<string, string> Of(string key)
        => Keys.TryGetValue(key, out var translations) ? translations : EquatableDictionary<string, string>.Empty;

    /// <summary>The catalog of <paramref name="model" />'s keys.</summary>
    public static TranslationCatalog Of(TranslationKeysGenerationModel? model)
    {
        if (model is null)
            return Empty;

        var keys = ImmutableDictionary.CreateBuilder<string, EquatableDictionary<string, string>>(StringComparer.Ordinal);
        Collect(model.RootKeys, model.Groups, keys);
        return new TranslationCatalog(keys.ToImmutable());
    }

    private static void Collect(
        EquatableArray<TranslationKeyModel> keys, EquatableArray<TranslationKeyGroupModel> groups,
        ImmutableDictionary<string, EquatableDictionary<string, string>>.Builder into)
    {
        foreach (var key in keys)
            into[key.FullKey] = key.Translations;

        foreach (var group in groups)
            Collect(group.Keys, group.NestedGroups, into);
    }
}
