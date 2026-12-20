using Pragmatic.Internationalization.Types;

namespace Pragmatic.Internationalization.Context;

/// <summary>
///     Options for configuring internationalization via dependency injection.
/// </summary>
/// <remarks>
///     <para>
///         These options are used by SystemConfigProvider (in AspNetCore package) to provide
///         default configuration values. Higher-priority providers can override these.
///     </para>
///     <para>
///         Configure via <c>AddPragmaticInternationalization(options => ...)</c>
///         or bind from appsettings.json via the "I18N" section.
///     </para>
/// </remarks>
/// <example>
/// <code>
/// // Configuration via code
/// services.AddPragmaticInternationalization(options =>
/// {
///     options.DefaultUICulture = CultureCode.Italian;
///     options.SupportedCultures = [CultureCode.Italian, CultureCode.English];
///     options.SyncScopes = true;
/// });
///
/// // Configuration via appsettings.json
/// {
///   "I18N": {
///     "DefaultUICulture": "it-IT",
///     "SupportedCultures": ["it-IT", "en-US"],
///     "SyncScopes": true
///   }
/// }
/// </code>
/// </example>
public sealed class I18NOptions
{
    /// <summary>
    ///     The configuration section name in appsettings.json.
    /// </summary>
    public const string SectionName = "I18N";

    #region Culture Settings

    /// <summary>
    ///     Gets or sets the default UI culture.
    /// </summary>
    /// <remarks>
    ///     Used for display labels, messages, and user-facing content.
    /// </remarks>
    public CultureCode? DefaultUICulture { get; set; }

    /// <summary>
    ///     Gets or sets the default data culture.
    /// </summary>
    /// <remarks>
    ///     Used for data storage, APIs, and serialization.
    ///     If not set, defaults to <see cref="DefaultUICulture"/>.
    /// </remarks>
    public CultureCode? DefaultDataCulture { get; set; }

    /// <summary>
    ///     Gets or sets the default content language: the translation of stored content a response shows, and a query filters and sorts on.
    /// </summary>
    /// <remarks>
    ///     If not set, the content follows the interface language of each request. A request names its own with
    ///     <see cref="ContentLanguageHeader" /> or <see cref="ContentQueryStringKey" />.
    /// </remarks>
    public CultureCode? DefaultContentCulture { get; set; }

    /// <summary>
    ///     Gets or sets whether to synchronize UI and Data cultures.
    /// </summary>
    /// <remarks>
    ///     When true, setting the UI culture automatically sets the Data culture.
    ///     Useful for simple sites where regional differences don't matter.
    ///     Default: false.
    /// </remarks>
    public bool SyncScopes { get; set; }

    /// <summary>
    ///     Gets or sets the list of supported cultures.
    /// </summary>
    /// <remarks>
    ///     If a requested culture is not in this list, the system falls back to
    ///     the default culture or returns an error.
    /// </remarks>
    public IReadOnlyList<CultureCode>? SupportedCultures { get; set; }

    /// <summary>
    ///     Gets or sets custom scope default cultures.
    /// </summary>
    /// <remarks>
    ///     Maps scope names to their default cultures. Populated automatically
    ///     when registering typed scopes via <c>I18NBuilder.AddScope&lt;TScope&gt;()</c>.
    /// </remarks>
    public IDictionary<string, CultureCode>? CustomScopes { get; set; }

    /// <summary>
    ///     Gets or sets the query-string key used to override the request culture.
    /// </summary>
    /// <remarks>
    ///     The ASP.NET Core culture middleware reads this key from the request query string
    ///     (e.g. <c>?culture=it-IT</c>). Default: <c>"culture"</c>.
    /// </remarks>
    public string QueryStringKey { get; set; } = "culture";

    /// <summary>
    ///     Gets or sets the query-string key that names the request's content language (<c>?contentCulture=it</c>). Default:
    ///     <c>"contentCulture"</c>. It wins over <see cref="ContentLanguageHeader" />.
    /// </summary>
    public string ContentQueryStringKey { get; set; } = "contentCulture";

    /// <summary>
    ///     The request header that names the request's content language, apart from the interface language <c>Accept-Language</c> names.
    /// </summary>
    /// <remarks>
    ///     Not the standard <c>Content-Language</c>, which describes the language of the request's own body, not the one a response is asked in.
    /// </remarks>
    public const string ContentLanguageHeader = "X-Content-Language";

    #endregion

    #region Localization Settings (for T class / string resources)

    /// <summary>
    ///     Path to the translations folder (relative to content root).
    /// </summary>
    public string TranslationsPath { get; set; } = "translations";

    /// <summary>
    ///     Whether to enable hot reload of translation files in development.
    /// </summary>
    public bool EnableHotReload { get; set; }

    /// <summary>
    ///     Custom fallback chain provider.
    /// </summary>
    /// <remarks>
    ///     Given a culture code, returns the ordered list of fallback cultures.
    ///     If not set, uses the default chain: requested → language-only → default.
    ///     The culture middleware puts the chain on the request's <see cref="I18NContext" />, where
    ///     <see cref="LocalizedString" /> follows it.
    /// </remarks>
    public Func<CultureCode, IReadOnlyList<CultureCode>>? FallbackChain { get; set; }

    #endregion

    #region Diagnostics

    /// <summary>
    ///     Whether to enable diagnostics (ActivitySource for tracing).
    /// </summary>
    public bool EnableDiagnostics { get; set; }

    #endregion

    #region Helpers

    /// <summary>
    ///     Gets the fallback cultures for the specified culture.
    /// </summary>
    public IReadOnlyList<CultureCode> GetFallbacks(CultureCode culture)
    {
        return GetFallbacks(culture, DefaultUICulture);
    }

    /// <summary>
    ///     Gets the fallback cultures for the specified culture, with <paramref name="defaultCulture" /> as the
    ///     default chain's last step: the default culture a request resolved (a tenant's, a user's, the
    ///     declared translations'), which need not be <see cref="DefaultUICulture" />.
    /// </summary>
    /// <remarks><see cref="FallbackChain" />, when set, answers instead.</remarks>
    public IReadOnlyList<CultureCode> GetFallbacks(CultureCode culture, CultureCode? defaultCulture)
    {
        if (FallbackChain is not null)
            return FallbackChain(culture);

        return GetDefaultFallbacks(culture, defaultCulture);
    }

    private static List<CultureCode> GetDefaultFallbacks(CultureCode culture, CultureCode? defaultCulture)
    {
        var fallbacks = new List<CultureCode>();

        // Add language-only culture if this has a country (e.g., "it-IT" → "it")
        if (culture.Country.HasValue)
        {
            var languageOnly = new CultureCode(culture.Language);
            if (!languageOnly.Equals(defaultCulture))
                fallbacks.Add(languageOnly);
        }

        // Add default culture if not already the requested culture
        if (defaultCulture.HasValue && !culture.Equals(defaultCulture.Value))
            fallbacks.Add(defaultCulture.Value);

        return fallbacks;
    }

    #endregion
}
