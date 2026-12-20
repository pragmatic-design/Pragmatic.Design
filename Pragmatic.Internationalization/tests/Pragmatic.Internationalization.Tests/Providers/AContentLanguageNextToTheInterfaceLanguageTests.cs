using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Pragmatic.Internationalization.AspNetCore.Middleware;
using Pragmatic.Internationalization.AspNetCore.Providers;
using Pragmatic.Internationalization.Context;
using Pragmatic.Internationalization.Types;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Internationalization.Tests.Providers;

/// <summary>
///     A request carries two languages (#1141): the interface's, which labels and messages are written in, and the content's, which a stored
///     <see cref="LocalizedString" /> is read in. An Italian user may work in an English interface on data entered in Italian.
/// </summary>
[Collection("I18nContext")]
public class AContentLanguageNextToTheInterfaceLanguageTests
{
    private static readonly CultureCode English = CultureCode.FromString("en");
    private static readonly CultureCode Italian = CultureCode.FromString("it");
    private static readonly CultureCode German = CultureCode.FromString("de");

    private static readonly LocalizedString Name = LocalizedString.From(("it", "Componente"), ("en", "Widget"), ("de", "Bauteil"));

    private static I18NOptions Supported(CultureCode? contentDefault = null) => new()
    {
        DefaultUICulture = English,
        DefaultContentCulture = contentDefault,
        SupportedCultures = [English, Italian, German]
    };

    [Fact]
    public async Task TheContentLanguageHeader_ReadsTheContentInItAndLeavesTheInterfaceAlone()
    {
        var seen = await RequestAsync(Supported(), request =>
        {
            request.Headers.AcceptLanguage = "en";
            request.Headers[I18NOptions.ContentLanguageHeader] = "it";
        });

        seen.Interface.Should().Be(English);
        seen.Content.Should().Be(Italian);
        seen.Name.Should().Be("Componente");
        seen.InterfaceText.Should().Be("Widget");
    }

    [Fact]
    public async Task TheQueryString_SetsTheContentLanguageToo()
    {
        var seen = await RequestAsync(Supported(), request =>
        {
            request.Headers.AcceptLanguage = "en";
            request.QueryString = new QueryString("?contentCulture=de");
        });

        seen.Content.Should().Be(German);
        seen.Name.Should().Be("Bauteil");
    }

    [Fact]
    public async Task WithNeither_TheContentLanguageIsTheInterfaces()
    {
        var seen = await RequestAsync(Supported(), request => request.Headers.AcceptLanguage = "de");

        seen.Interface.Should().Be(German);
        seen.Content.Should().Be(German);
        seen.Name.Should().Be("Bauteil");
    }

    [Fact]
    public async Task AProvidersDefault_IsTheContentLanguageOfARequestThatNamesNone()
    {
        var seen = await RequestAsync(Supported(contentDefault: Italian), request => request.Headers.AcceptLanguage = "de");

        seen.Interface.Should().Be(German);
        seen.Content.Should().Be(Italian);
    }

    [Fact]
    public async Task TheRequestsContentLanguage_WinsOverTheProvidersDefault()
    {
        var seen = await RequestAsync(Supported(contentDefault: Italian), request => request.Headers[I18NOptions.ContentLanguageHeader] = "de");

        seen.Content.Should().Be(German);
    }

    [Fact]
    public async Task AContentLanguageTheApplicationDoesNotSupport_IsIgnored()
    {
        var seen = await RequestAsync(Supported(), request =>
        {
            request.Headers.AcceptLanguage = "en";
            request.Headers[I18NOptions.ContentLanguageHeader] = "ja";
        });

        seen.Content.Should().Be(English);
    }

    [Fact]
    public void ACultureTheValueLacks_FollowsTheContentLanguagesChain_ThenAnyTranslation()
    {
        var snapshot = I18NContext.Capture();
        try
        {
            I18NContext.SetCulture(English);
            I18NContext.SetContentCulture(CultureCode.FromString("fr"));

            LocalizedString.From(("it", "Componente"), ("de", "Bauteil")).Content.Should().Be("Bauteil", "no fr, no en: the ordinal-smallest culture");
            LocalizedString.From(("it", "Componente"), ("en", "Widget")).Content.Should().Be("Widget");
            I18NContext.Current.TranslationOrder(CultureCode.FromString("fr-CA")).Should().Equal("fr-CA", "fr", "en");
        }
        finally
        {
            I18NContext.Restore(snapshot);
        }
    }

    /// <summary>
    ///     A query names the cultures it reads: after the chain, the supported cultures in ordinal order stand for "any translation" — the one
    ///     <see cref="LocalizedString.Content" /> picks whenever the stored cultures are supported ones.
    /// </summary>
    [Fact]
    public void AQuerysOrder_AddsTheOtherSupportedCulturesInOrdinalOrder()
    {
        var context = I18NContext.FromConfig(new I18NConfig
        {
            DefaultUICulture = English,
            SupportedCultures = [CultureCode.FromString("it"), CultureCode.FromString("de"), English, CultureCode.FromString("fr")],
        });

        context.QueryTranslationOrder("fr-CA").Should().Equal("fr-CA", "fr", "en", "de", "it");
        I18NContext.ForCulture("it").QueryTranslationOrder("it").Should().Equal("it", "en");
    }

    [Fact]
    public void SettingTheInterfaceLanguage_MovesAContentLanguageNobodySet_AndKeepsOneThatWasSet()
    {
        var snapshot = I18NContext.Capture();
        try
        {
            I18NContext.SetCulture(Italian);
            I18NContext.Current.ContentCulture.Should().Be(Italian);

            I18NContext.SetContentCulture(German);
            I18NContext.SetCulture(English);
            I18NContext.Current.ContentCulture.Should().Be(German);
        }
        finally
        {
            I18NContext.Restore(snapshot);
        }
    }

    private sealed record Seen(CultureCode Interface, CultureCode Content, string Name, string InterfaceText);

    private static async Task<Seen> RequestAsync(I18NOptions options, Action<HttpRequest> arrange)
    {
        var opts = Options.Create(options);
        var resolver = new I18NConfigResolver([new SystemConfigProvider(opts)]);
        Seen? seen = null;
        var middleware = new I18NContextMiddleware(_ =>
        {
            var current = I18NContext.Current;
            seen = new Seen(current.UICulture, current.ContentCulture, Name.Content, Name.Value);
            return Task.CompletedTask;
        });

        var context = new DefaultHttpContext();
        arrange(context.Request);

        var snapshot = I18NContext.Capture();
        try
        {
            await middleware.InvokeAsync(context, resolver, opts).ConfigureAwait(false);
        }
        finally
        {
            I18NContext.Restore(snapshot);
        }

        return seen!;
    }
}
