using Pragmatic.Internationalization.Providers;

namespace Pragmatic.Persistence.Interchange;

/// <summary>
///     A column's header in an exported file, and the names an imported file may give it: the column's name, or its translation under
///     <c>{entity}.{column}</c> (<c>property.city</c>), the key a module's translation file already gives an entity's labels.
/// </summary>
public static class InterchangeHeaders
{
    /// <summary>The translation key of <paramref name="column" /> of <paramref name="entity" />, both as the grid names them.</summary>
    public static string Key(string entity, string column) => $"{entity}.{column}";

    /// <summary>The header of <paramref name="column" />: its translation in the current culture when there is one, its name otherwise.</summary>
    public static string Text(IStringLocalizer? localizer, string entity, string column)
    {
        if (localizer is null)
            return column;
        var translated = localizer[Key(entity, column)];
        return translated.IsLocalized && !string.IsNullOrWhiteSpace(translated.Value) ? translated.Value : column;
    }
}
