using Pragmatic.Internationalization.Context;

namespace Pragmatic.Internationalization.Types;

/// <summary>
///     The content language's members of <see cref="LocalizedString" /> (#1141): stored content is read in
///     <see cref="I18NContext.ContentCulture" />, and a client that sends one text writes that language's entry only.
/// </summary>
public sealed partial class LocalizedString
{
    /// <summary>
    ///     The translation in the content language (<see cref="I18NContext.ContentCulture" />), with the fallback of <see cref="Get(string)" />:
    ///     what a generated mapping reads when it turns a stored value into a <c>string</c>.
    /// </summary>
    /// <remarks>
    ///     <see cref="Value" /> stays the interface language's, which is what a translation the application ships (the generated <c>T</c> class)
    ///     is read in. The two are the same text until a request names a content language apart from its interface language.
    /// </remarks>
    public string Content => Get(I18NContext.Current.ContentCulture.Code);

    /// <summary>
    ///     True for a value a client sent as a single text, not as an object of translations: writing it onto a stored value sets the content
    ///     language's entry and keeps the others (<see cref="WriteOnto" />), where an object replaces them all.
    /// </summary>
    public bool WritesOneEntry { get; private set; }

    /// <summary>
    ///     A single text in the content language (<see cref="I18NContext.ContentCulture" />), to be merged into a stored value rather than to
    ///     replace it: what the JSON converter reads from a plain string.
    /// </summary>
    public static LocalizedString ContentEntry(string text)
    {
        Ensure.Ensure.ThrowIfNull(text);
        var entry = new LocalizedString { WritesOneEntry = true };
        entry._values[I18NContext.Current.ContentCulture.Code] = text;
        return entry;
    }

    /// <summary>
    ///     What a write of <paramref name="incoming" /> leaves on a member that holds <paramref name="stored" />: the stored translations with the
    ///     incoming entries over them when <paramref name="incoming" /> <see cref="WritesOneEntry" />, else <paramref name="incoming" /> as it is.
    ///     A new instance in the first case; the stored one is not changed.
    /// </summary>
    /// <remarks>
    ///     A generated write calls it for every translated member it assigns. A null <paramref name="incoming" /> (a non-nullable member the
    ///     request left out) is returned as it is, as the assignment it replaces wrote it.
    /// </remarks>
    public static LocalizedString WriteOnto(LocalizedString? stored, LocalizedString incoming)
    {
        if (incoming is null || !incoming.WritesOneEntry)
            return incoming!;

        var merged = new LocalizedString();
        if (stored is not null)
        {
            foreach (var (culture, text) in stored._values)
                merged._values[culture] = text;
        }

        foreach (var (culture, text) in incoming._values)
            merged._values[culture] = text;
        return merged;
    }
}
