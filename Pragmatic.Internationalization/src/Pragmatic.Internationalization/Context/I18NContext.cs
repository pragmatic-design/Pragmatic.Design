using System.Collections.Frozen;
using System.Globalization;
using Pragmatic.Internationalization.Scopes;
using Pragmatic.Internationalization.Types;
using static Pragmatic.Ensure.Ensure;

namespace Pragmatic.Internationalization.Context;

/// <summary>
///     Unified internationalization context providing both globalization (formatting) and localization (translations).
///     Thread-safe via AsyncLocal storage.
/// </summary>
/// <remarks>
///     <para>
///         This context combines both culture-aware formatting (numbers, dates, money) and
///         translation/localization features into a single, easy-to-use API.
///     </para>
///     <para>
///         Supports multiple culture scopes: UI (for display), Data (for storage/APIs),
///         and custom scopes (for specific purposes like invoicing).
///     </para>
///     <para>
///         In ASP.NET Core, the context is typically set by middleware based on request headers
///         or user preferences. In other scenarios (console apps, tests), use <see cref="SetCulture(CultureCode)"/>
///         or configure via <see cref="SetFromConfig(I18NConfig)"/>.
///     </para>
/// </remarks>
public sealed partial class I18NContext : IGlobalizationContext
{
    private static readonly AsyncLocal<I18NContext?> SCurrent = new();

    private readonly FrozenDictionary<string, CultureCode> _customScopes;

    // The content language a request, a provider or SetContentCulture named; null follows the interface language.
    private readonly CultureCode? _contentCulture;

    private I18NContext(
        CultureCode uiCulture,
        CultureCode dataCulture,
        CurrencyCode? preferredCurrency,
        bool syncScopes,
        FrozenDictionary<string, CultureCode>? customScopes,
        Func<CultureCode, IReadOnlyList<CultureCode>>? fallbackChain,
        CultureCode? contentCulture,
        IReadOnlyList<CultureCode>? supportedCultures)
    {
        UICulture = uiCulture;
        DataCulture = dataCulture;
        _contentCulture = contentCulture;
        SupportedCultures = supportedCultures ?? [];
        PreferredCurrency = preferredCurrency;
        SyncScopes = syncScopes;
        _customScopes = customScopes ?? FrozenDictionary<string, CultureCode>.Empty;
        FallbackChain = fallbackChain;
    }

    // ══════════════════════════════════════════════════════════════
    // Current Context
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    ///     Gets or sets the current internationalization context.
    ///     Falls back to a default context using CultureInfo.CurrentCulture if not set.
    /// </summary>
    public static I18NContext Current
    {
        get => SCurrent.Value ?? FromCurrentThread();
        set => SCurrent.Value = value;
    }

    /// <summary>
    ///     Gets the effective culture - from context if available, otherwise CurrentCulture.
    ///     Used by formatting extensions.
    /// </summary>
    internal static CultureInfo EffectiveCulture
        => SCurrent.Value?.UICulture.ToCultureInfo() ?? CultureInfo.CurrentCulture;

    // ══════════════════════════════════════════════════════════════
    // Culture Properties (Multi-Scope)
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    ///     Gets the UI culture for display (labels, messages, user-facing content).
    /// </summary>
    public CultureCode UICulture { get; }

    /// <summary>
    ///     Gets the Data culture for storage and APIs.
    /// </summary>
    public CultureCode DataCulture { get; }

    /// <summary>
    ///     The language stored content is read in: which translation of a <see cref="LocalizedString" /> a response shows, and a query
    ///     filters and sorts on. The interface language (<see cref="UICulture" />) unless a request, a provider or
    ///     <see cref="SetContentCulture" /> names another: an Italian user may work in an English interface on data entered in Italian.
    /// </summary>
    public CultureCode ContentCulture => _contentCulture ?? UICulture;

    /// <summary>
    ///     The cultures a <see cref="LocalizedString" /> read in <paramref name="culture" /> tries, in order: the culture, its language
    ///     (<c>it-IT</c> → <c>it</c>), each culture of <see cref="FallbackChain" /> and its language, then <c>en</c>; each once. After them a
    ///     read takes the translation of the ordinal-smallest culture, whatever it is. The same order a query filters and sorts a translated
    ///     value in, so a grid is ordered by what its rows show.
    /// </summary>
    public IReadOnlyList<string> TranslationOrder(string culture) => BuildTranslationOrder(culture);

    private List<string> BuildTranslationOrder(string culture)
    {
        ThrowIfNull(culture);
        var order = new List<string>(6);
        AddWithLanguage(order, culture);
        if (FallbackChain is { } chain && Types.CultureCode.TryFromString(culture, out var requested))
        {
            foreach (var fallback in chain(requested))
                AddWithLanguage(order, fallback.Code);
        }

        Add(order, "en");
        return order;

        static void AddWithLanguage(List<string> order, string culture)
        {
            Add(order, culture);
            var dash = culture.IndexOf('-');
            if (dash > 0)
                Add(order, culture[..dash]);
        }

        static void Add(List<string> order, string culture)
        {
            if (culture.Length > 0 && !order.Contains(culture, StringComparer.OrdinalIgnoreCase))
                order.Add(culture);
        }
    }

    /// <summary>
    ///     The cultures the application supports, as the configuration the context was built from declared them; empty when it restricts
    ///     nothing or the context was not built from one.
    /// </summary>
    public IReadOnlyList<CultureCode> SupportedCultures { get; }

    /// <summary>
    ///     The cultures a query tries for a translated value read in <paramref name="culture" />: <see cref="TranslationOrder" />, then every
    ///     other supported culture (<see cref="SupportedCultures" />) in ordinal order, each once.
    /// </summary>
    /// <remarks>
    ///     A statement names the cultures it reads, so it cannot take "any translation there is" the way <see cref="LocalizedString.Get(string)" />
    ///     does last. The supported cultures in ordinal order stand for it: the same text whenever a stored value holds only supported cultures,
    ///     which is what a write in the content language leaves (#1141). An application that declares none has no such step in its queries.
    /// </remarks>
    public IReadOnlyList<string> QueryTranslationOrder(string culture)
    {
        var order = BuildTranslationOrder(culture);
        var rest = new List<string>(SupportedCultures.Count);
        foreach (var supported in SupportedCultures)
        {
            if (!order.Contains(supported.Code, StringComparer.OrdinalIgnoreCase) && !rest.Contains(supported.Code, StringComparer.OrdinalIgnoreCase))
                rest.Add(supported.Code);
        }

        rest.Sort(StringComparer.Ordinal);
        order.AddRange(rest);
        return order;
    }

    /// <summary>
    ///     Gets whether UI and Data scopes are synchronized.
    /// </summary>
    public bool SyncScopes { get; }

    /// <summary>
    ///     Gets a custom scope's culture.
    /// </summary>
    /// <param name="scopeName">The scope name (e.g., "invoicing").</param>
    /// <returns>The culture for the scope, or <see cref="UICulture"/> if not set.</returns>
    public CultureCode GetScope(string scopeName)
    {
        ThrowIfNullOrWhiteSpace(scopeName, nameof(scopeName));
        return _customScopes.TryGetValue(scopeName, out var culture) ? culture : UICulture;
    }

    /// <summary>
    ///     Gets a strongly-typed scope's culture.
    /// </summary>
    /// <typeparam name="TScope">The scope type implementing <see cref="ICultureScope"/>.</typeparam>
    /// <returns>The culture for the scope, or <typeparamref name="TScope"/>.DefaultCulture if not set.</returns>
    public CultureCode GetScope<TScope>() where TScope : ICultureScope
    {
        return _customScopes.TryGetValue(TScope.Name, out var culture)
            ? culture
            : TScope.DefaultCulture;
    }

    /// <summary>
    ///     Gets the application's fallback chain: given a culture, the cultures to try, in order, when a
    ///     value is missing in it. <see langword="null" /> when the context carries none.
    /// </summary>
    /// <remarks>
    ///     The ASP.NET Core culture middleware sets it from <see cref="I18NOptions.FallbackChain" />, or the
    ///     default chain ending in the default culture the request resolved. <see cref="LocalizedString" />
    ///     follows it after the culture and its language, before <c>"en"</c>.
    /// </remarks>
    public Func<CultureCode, IReadOnlyList<CultureCode>>? FallbackChain { get; }

    // ══════════════════════════════════════════════════════════════
    // Backward Compatibility Aliases
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    ///     Gets the primary culture (alias for <see cref="UICulture"/>).
    /// </summary>
    public CultureInfo Culture => UICulture.ToCultureInfo();

    /// <summary>
    ///     Gets the culture code string (e.g., "en", "it-IT").
    /// </summary>
    public string CultureCode => UICulture.Code;

    // ══════════════════════════════════════════════════════════════
    // Currency
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    ///     Gets the default currency based on the UI culture's country.
    /// </summary>
    public CurrencyCode DefaultCurrency => UICulture.DefaultCurrency;

    /// <summary>
    ///     Gets the preferred currency (can override <see cref="DefaultCurrency"/>).
    /// </summary>
    public CurrencyCode? PreferredCurrency { get; }

    /// <summary>
    ///     Gets the effective currency (preferred if set, otherwise default).
    /// </summary>
    public CurrencyCode Currency => PreferredCurrency ?? DefaultCurrency;

    /// <inheritdoc />
    string? IGlobalizationContext.CurrencyCode => Currency.Code;

    // ══════════════════════════════════════════════════════════════
    // Factory Methods
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    ///     Creates a new context from a resolved configuration.
    /// </summary>
    public static I18NContext FromConfig(I18NConfig config)
    {
        return FromConfig(config, fallbackChain: null);
    }

    /// <summary>
    ///     Creates a new context from a resolved configuration and the application's fallback chain.
    /// </summary>
    /// <param name="config">The resolved configuration.</param>
    /// <param name="fallbackChain">The cultures to try when a value is missing; see <see cref="FallbackChain" />.</param>
    public static I18NContext FromConfig(I18NConfig config, Func<CultureCode, IReadOnlyList<CultureCode>>? fallbackChain)
    {
        ThrowIfNull(config);

        var uiCulture = config.DefaultUICulture
            ?? throw I18NConfigurationException.NoUICultureConfigured();

        var dataCulture = config.DefaultDataCulture ?? uiCulture;
        var syncScopes = config.SyncScopes ?? false;

        return new I18NContext(
            uiCulture: uiCulture,
            dataCulture: syncScopes ? uiCulture : dataCulture,
            preferredCurrency: config.PreferredCurrency,
            syncScopes: syncScopes,
            customScopes: config.CustomScopes?.ToFrozenDictionary(),
            fallbackChain: fallbackChain,
            contentCulture: config.DefaultContentCulture,
            supportedCultures: config.SupportedCultures);
    }

    /// <summary>
    ///     Creates a new context for the specified UI culture.
    /// </summary>
    public static I18NContext ForCulture(CultureCode culture)
    {
        return new I18NContext(
            uiCulture: culture,
            dataCulture: culture,
            preferredCurrency: null,
            syncScopes: true,
            customScopes: null,
            fallbackChain: null,
            contentCulture: null,
            supportedCultures: null);
    }

    /// <summary>
    ///     Creates a new context for the specified culture string.
    /// </summary>
    public static I18NContext ForCulture(string culture)
    {
        return ForCulture(Types.CultureCode.FromString(culture));
    }

    /// <summary>
    ///     Creates a new context for the specified CultureInfo.
    /// </summary>
    public static I18NContext ForCulture(CultureInfo culture)
    {
        ThrowIfNull(culture);
        return ForCulture(Types.CultureCode.FromCultureInfo(culture));
    }

    private static I18NContext FromCurrentThread()
    {
        var culture = Types.CultureCode.FromCultureInfo(CultureInfo.CurrentCulture);
        return ForCulture(culture);
    }

    // ══════════════════════════════════════════════════════════════
    // Thread Culture Synchronization
    // ══════════════════════════════════════════════════════════════

    private static void SyncThreadCulture()
    {
        var current = SCurrent.Value;
        if (current is null)
            return;

        Thread.CurrentThread.CurrentUICulture = current.UICulture.ToCultureInfo();
        Thread.CurrentThread.CurrentCulture = current.DataCulture.ToCultureInfo();
    }
}
