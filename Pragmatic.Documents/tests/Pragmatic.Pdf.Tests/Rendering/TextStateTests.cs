using Pragmatic.Imaging.Codecs;
using static Pragmatic.Pdf.Tests.Rendering.RenderFiles;
using static Pragmatic.Pdf.Tests.Rendering.TextFiles;

namespace Pragmatic.Pdf.Tests.Rendering;

/// <summary>
///     The text state and the text-positioning operators of ISO 32000-1 §9.3 and §9.4, each checked against a second content
///     stream that puts the same glyphs in the same place by other operators: spacing against TJ adjustments, leading against
///     Td, horizontal scaling against a scaled text matrix. Each also checks that the operator moved something, so a renderer
///     that ignored both would not pass.
/// </summary>
public class TextStateTests
{
    [Fact]
    public void Character_spacing_moves_each_glyph_after_the_first_as_a_TJ_adjustment_would()
    {
        AssertSameAs("2 Tc (AVA) Tj", "[(A) -100 (V) -100 (A)] TJ", "(AVA) Tj");
    }

    [Fact]
    public void Word_spacing_moves_only_after_the_single_byte_space()
    {
        AssertSameAs("5 Tw (A B A) Tj", "[(A ) -250 (B ) -250 (A)] TJ", "(A B A) Tj");
    }

    [Fact]
    public void Word_spacing_does_not_apply_to_a_two_byte_code_32_of_a_composite_font()
    {
        var font = DejaVuSans;
        byte[] Pdf(string spacing) =>
            Page($"BT /F1 20 Tf 10 50 Td {spacing} <00200024002000240020> Tj ET",
                file => Fonts(("F1", Composite(file, "CIDFontType2", "FontFile2", font, 6000, GlyphWidths(font)))));

        using var spaced = Render(Pdf("30 Tw"));
        using var plain = Render(Pdf(""));
        Assert.NotNull(Ink(plain));
        AssertSameImage(plain, spaced);
    }

    [Fact]
    public void Horizontal_scaling_narrows_glyphs_and_advances_as_a_scaled_text_matrix_does()
    {
        using var scaled = Render(StandardPage("BT /F1 20 Tf 10 50 Td 50 Tz (AVA) Tj ET"));
        using var matrix = Render(StandardPage("BT /F1 20 Tf 0.5 0 0 1 10 50 Tm (AVA) Tj ET"));
        using var plain = Render(StandardPage("BT /F1 20 Tf 10 50 Td (AVA) Tj ET"));

        AssertSameImage(matrix, scaled);
        Assert.True(Differing(plain, scaled) > 50);
    }

    [Fact]
    public void Rise_lifts_the_glyphs_off_the_baseline()
    {
        using var risen = Render(StandardPage("BT /F1 20 Tf 10 50 Td 5 Ts (AVA) Tj ET"));
        using var moved = Render(StandardPage("BT /F1 20 Tf 10 55 Td (AVA) Tj ET"));
        using var plain = Render(StandardPage("BT /F1 20 Tf 10 50 Td (AVA) Tj ET"));

        AssertSameImage(moved, risen);
        Assert.True(Differing(plain, risen) > 50);
    }

    [Fact]
    public void T_star_and_the_quote_operators_start_the_next_line_one_leading_below_the_last()
    {
        var expected = "(A) Tj 0 -14 Td (B) Tj";
        AssertSameAs("14 TL (A) Tj T* (B) Tj", expected, "(A) Tj (B) Tj");
        AssertSameAs("14 TL (A) Tj (B) '", expected, "(A) Tj (B) Tj");
        AssertSameAs("14 TL (A) Tj 5 2 (B C) \"", "(A) Tj 0 -14 Td 5 Tw 2 Tc (B C) Tj", "(A) Tj (B C) Tj");
    }

    [Fact]
    public void TD_sets_the_leading_T_star_then_uses()
    {
        AssertSameAs("(A) Tj 0 -14 TD (B) Tj T* (C) Tj", "(A) Tj 0 -14 Td (B) Tj 0 -14 Td (C) Tj", "(A) Tj 0 -14 Td (B) Tj (C) Tj");
    }

    [Fact]
    public void A_negative_TJ_number_moves_the_next_glyph_right_and_a_positive_one_left()
    {
        using var apart = Render(StandardPage("BT /F1 20 Tf 10 50 Td [(A) -500 (B)] TJ ET"));
        using var together = Render(StandardPage("BT /F1 20 Tf 10 50 Td [(A) 500 (B)] TJ ET"));
        using var plain = Render(StandardPage("BT /F1 20 Tf 10 50 Td (AB) Tj ET"));

        var plainInk = Ink(plain)!.Value;
        Assert.Equal(plainInk.Right + 10, Ink(apart)!.Value.Right, 1.0);
        Assert.Equal(plainInk.Right - 10, Ink(together)!.Value.Right, 1.0);
    }

    [Fact]
    public void Text_takes_the_fill_colour_and_lands_on_the_baseline_the_text_matrix_names()
    {
        using var image = Render(StandardPage("BT 1 0 0 rg /F1 40 Tf 20 30 Td (H) Tj ET"));

        var (left, top, right, bottom) = Ink(image)!.Value;
        Assert.InRange(left, 20, 26); // Liberation Sans's H starts about 0.08 em right of its origin
        Assert.Equal(69, bottom, 1.0); // the baseline at y 30 is the pixel row 100 - 30, the H sitting on it
        Assert.InRange(69 - top, 26, 30); // a cap height of about 0.69 em at 40 points
        Assert.InRange(right - left, 20, 26);
        Assert.True(Count(image, 255, 0, 0) > 200);
    }

    private static void AssertSameAs(string shown, string expected, string without)
    {
        using var actual = Render(StandardPage($"BT /F1 20 Tf 10 64 Td {shown} ET"));
        using var reference = Render(StandardPage($"BT /F1 20 Tf 10 64 Td {expected} ET"));
        using var plain = Render(StandardPage($"BT /F1 20 Tf 10 64 Td {without} ET"));

        AssertSameImage(reference, actual);
        Assert.True(Differing(plain, actual) > 20, "The operator under test moved nothing.");
    }

    private static byte[] StandardPage(string content) => Page(content, file => Fonts(("F1", Standard(file, "Helvetica"))));
}
