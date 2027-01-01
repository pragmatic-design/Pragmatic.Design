using System.Text.RegularExpressions;
using Pragmatic.Pdf.Objects;
using static Pragmatic.Pdf.Tests.Redaction.RedactionFiles;

namespace Pragmatic.Pdf.Tests.Redaction;

/// <summary>
///     Finding areas to redact: text as it is, a regular expression, and the presets, each of which accepts only what its check
///     digits or check letter confirm, so text shaped like one is left alone.
/// </summary>
public class RedactionSearchTests
{
    // Courier is 600 thousandths wide for every glyph: at 10 points each character is 6 points, so columns are exact.
    private static byte[] Lines(params string[] lines) => Build(writer =>
    {
        var content = new System.Text.StringBuilder("BT /F1 10 Tf 100 700 Td 14 TL\n");
        foreach (var line in lines)
            content.Append('(').Append(line).Append(") Tj T*\n");
        content.Append("ET");
        Page(writer, new PdfDictionary().Set("Font", new PdfDictionary().Set("F1", Font(writer, "Courier"))), content.ToString());
    });

    private static IReadOnlyList<PdfRedactionArea> Find(byte[] pdf, PdfRedactionSearch search) => Ok(Open(pdf).FindRedactions(search));

    [Fact]
    public void Text_is_found_as_the_box_around_its_characters()
    {
        var area = Assert.Single(Find(Lines("Name: JOHN SMITH, tel 555"), new PdfRedactionSearch { Text = "JOHN SMITH" }));

        Assert.Equal(1, area.Page);
        Assert.Equal(100 + 6 * 6, area.Bounds.Left, 3);
        Assert.Equal(100 + 16 * 6, area.Bounds.Right, 3);
        Assert.Equal(PdfColor.Black, area.Fill);
    }

    [Fact]
    public void Text_matches_regardless_of_case_only_when_asked()
    {
        var pdf = Lines("Secret and SECRET");

        Assert.Empty(Find(pdf, new PdfRedactionSearch { Text = "secret" }));
        Assert.Single(Find(pdf, new PdfRedactionSearch { Text = "SECRET" }));
        Assert.Equal(2, Find(pdf, new PdfRedactionSearch { Text = "secret", IgnoreCase = true }).Count);
    }

    [Fact]
    public void A_pattern_finds_every_match_on_every_line()
    {
        var areas = Find(Lines("order 1234", "order 98765", "none"), new PdfRedactionSearch { Pattern = new Regex(@"\d{4,}") });

        Assert.Equal(2, areas.Count);
        Assert.True(areas[0].Bounds.Bottom > areas[1].Bounds.Bottom);
    }

    [Fact]
    public void The_email_preset_finds_addresses()
    {
        var areas = Find(Lines("write to mario.rossi@example.it or", "a.b+c@mail.example.com today"), new PdfRedactionSearch { Preset = PdfRedactionPattern.Email });

        Assert.Equal(2, areas.Count);
        Assert.Equal(100 + 9 * 6, areas[0].Bounds.Left, 3);
        Assert.Equal(100 + 31 * 6, areas[0].Bounds.Right, 3);
    }

    [Fact]
    public void The_iban_preset_accepts_only_check_digits_that_are_right()
    {
        // The second differs from the first in its check digits alone; the third is a German IBAN written in groups.
        var areas = Find(
            Lines("pay IT60X0542811101000000123456 now", "or IT61X0542811101000000123456", "DE89 3704 0044 0532 0130 00 thanks"),
            new PdfRedactionSearch { Preset = PdfRedactionPattern.Iban });

        Assert.Equal(2, areas.Count);
        Assert.Equal(100 + 4 * 6, areas[0].Bounds.Left, 3);
        Assert.Equal(100 + 31 * 6, areas[0].Bounds.Right, 3);
        Assert.Equal(100, areas[1].Bounds.Left, 3);
        Assert.Equal(100 + 27 * 6, areas[1].Bounds.Right, 3); // the word after the groups is left out
    }

    [Fact]
    public void The_fiscal_code_preset_accepts_only_a_check_letter_that_is_right()
    {
        var areas = Find(Lines("CF RSSMRA85T10A562S ok", "CF RSSMRA85T10A562T no"), new PdfRedactionSearch { Preset = PdfRedactionPattern.ItalianFiscalCode });

        var area = Assert.Single(areas);
        Assert.Equal(100 + 3 * 6, area.Bounds.Left, 3);
        Assert.Equal(100 + 19 * 6, area.Bounds.Right, 3);
    }

    [Fact]
    public void A_search_limited_to_pages_looks_at_those_only()
    {
        var pdf = Build(writer =>
        {
            var fonts = new PdfDictionary().Set("Font", new PdfDictionary().Set("F1", Font(writer, "Courier")));
            Page(writer, fonts, "BT /F1 10 Tf 100 700 Td (secret) Tj ET");
            Page(writer, fonts, "BT /F1 10 Tf 100 700 Td (secret) Tj ET");
        });

        var area = Assert.Single(Find(pdf, new PdfRedactionSearch { Text = "secret", Pages = [2] }));
        Assert.Equal(2, area.Page);
    }

    [Fact]
    public void A_search_gives_exactly_one_thing_to_look_for()
    {
        var document = Open(Lines("x"));

        Assert.Throws<ArgumentException>(() => document.FindRedactions(new PdfRedactionSearch()));
        Assert.Throws<ArgumentException>(() => document.FindRedactions(new PdfRedactionSearch { Text = "a", Preset = PdfRedactionPattern.Email }));
        Assert.Throws<ArgumentException>(() => document.FindRedactions(new PdfRedactionSearch { Text = "" }));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.FindRedactions(new PdfRedactionSearch { Text = "a", Pages = [2] }));
    }
}
