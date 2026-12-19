using System.Text.Json;
using Pragmatic.Internationalization.AspNetCore.Json.Converters;
using Pragmatic.Internationalization.Context;
using Pragmatic.Internationalization.Types;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Internationalization.Tests.Json;

/// <summary>
///     A client that sends a translated member as a single text writes the content language's entry and keeps the others (#1141); an
///     object of translations still replaces them all.
/// </summary>
[Collection("I18nContext")]
public class ASingleTextWritesTheContentLanguagesEntryTests
{
    private static readonly LocalizedString Stored = LocalizedString.From(("en", "Widget"), ("de", "Bauteil"));

    [Fact]
    public void ASingleText_SetsTheContentLanguage_AndKeepsTheStoredOthers()
    {
        var written = InContentLanguage("it", () => LocalizedString.WriteOnto(Stored, Read("\"Componente\"")));

        written.GetExact("it").Should().Be("Componente");
        written.GetExact("en").Should().Be("Widget");
        written.GetExact("de").Should().Be("Bauteil");
        Stored.HasCulture("it").Should().BeFalse("the stored value is not changed in place");
    }

    [Fact]
    public void ASingleText_InTheLanguageAlreadyStored_ReplacesThatEntryOnly()
    {
        var written = InContentLanguage("en", () => LocalizedString.WriteOnto(Stored, Read("\"Gadget\"")));

        written.GetExact("en").Should().Be("Gadget");
        written.GetExact("de").Should().Be("Bauteil");
    }

    [Fact]
    public void AnObject_StillReplacesEveryTranslation()
    {
        var written = InContentLanguage("it", () => LocalizedString.WriteOnto(Stored, Read("{\"it\":\"Componente\"}")));

        written.GetExact("it").Should().Be("Componente");
        written.HasCulture("en").Should().BeFalse();
        written.HasCulture("de").Should().BeFalse();
    }

    [Fact]
    public void ASingleText_OntoNothingStored_IsThatEntryAlone()
    {
        var written = InContentLanguage("it", () => LocalizedString.WriteOnto(null, Read("\"Componente\"")));

        written.Count.Should().Be(1);
        written.GetExact("it").Should().Be("Componente");
    }

    private static LocalizedString Read(string json)
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(new LocalizedStringJsonConverter());
        return JsonSerializer.Deserialize<LocalizedString>(json, options)!;
    }

    private static LocalizedString InContentLanguage(string culture, Func<LocalizedString> write)
    {
        var snapshot = I18NContext.Capture();
        try
        {
            I18NContext.SetCulture("en");
            I18NContext.SetContentCulture(CultureCode.FromString(culture));
            return write();
        }
        finally
        {
            I18NContext.Restore(snapshot);
        }
    }
}
