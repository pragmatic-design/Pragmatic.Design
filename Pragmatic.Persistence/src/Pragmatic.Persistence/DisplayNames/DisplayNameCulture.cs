using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Internationalization.Context;

namespace Pragmatic.Persistence.DisplayNames;

/// <summary>
///     The language a <c>[HasDisplayName]</c> name falls back to: the language of the host's default culture, read in the scope that recomputes
///     (it may be a tenant's own), or <c>en</c> where the host configured no culture service.
/// </summary>
/// <remarks>
///     The language, not the culture: a name is keyed by the language a pattern is written in, and a reader in <c>en-US</c> finds <c>en</c>
///     through the same chain every localized read walks.
/// </remarks>
public static class DisplayNameCulture
{
    /// <summary>The language used where the host configured none.</summary>
    public const string Fallback = "en";

    /// <summary>The fallback language in the scope <paramref name="services" />.</summary>
    public static string Of(IServiceProvider services)
    {
        Ensure.Ensure.ThrowIfNull(services);
        return services.GetService<IConfiguredCultures>() is { } cultures ? cultures.Default.Language.Code : Fallback;
    }
}
