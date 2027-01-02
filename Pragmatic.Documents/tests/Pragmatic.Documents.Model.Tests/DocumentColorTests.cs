using Pragmatic.Documents.Model;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Documents.Model.Tests;

/// <summary>The colour syntax the style properties take: RGB as before, process CMYK and spot colours, each read back exactly.</summary>
public class DocumentColorTests
{
    [Theory]
    [InlineData("#FF8000")]
    [InlineData("FF8000")]
    [InlineData("#F80")]
    public void Rgb_is_read_in_each_form(string value)
    {
        var color = DocumentColor.Parse(value);

        color.Kind.Should().Be(DocumentColorKind.Rgb);
        color.ToRgbHex().Should().Be(value == "#F80" ? "FF8800" : "FF8000");
    }

    [Fact]
    public void A_highlight_name_is_rgb()
        => DocumentColor.Parse("darkBlue").ToRgbHex().Should().Be("000080");

    [Fact]
    public void Cmyk_keeps_its_inks_as_fractions_or_percentages()
    {
        var color = DocumentColor.Parse("cmyk(0, 91%, 0.76, 0)");

        color.Kind.Should().Be(DocumentColorKind.Cmyk);
        // 91% is 91 / 100, a hair away from the literal 0.91 in binary.
        (color.Cyan, Math.Round(color.Magenta, 9), color.Yellow, color.Black).Should().Be((0.0, 0.91, 0.76, 0.0));
        // Shown without a profile where only RGB is held: no cyan or black leaves the red whole.
        color.ToRgbHex().Should().Be("FF173D"); // 255, 0.09 × 255, 0.24 × 255
    }

    [Fact]
    public void A_spot_colour_keeps_its_ink_tint_and_alternate()
    {
        var color = DocumentColor.Parse("spot(\"PANTONE 185 C, coated\", 50%, cmyk(0, 0.91, 0.76, 0))");

        color.Kind.Should().Be(DocumentColorKind.Spot);
        color.SpotName.Should().Be("PANTONE 185 C, coated");
        color.Tint.Should().Be(0.5);
        (color.Cyan, color.Magenta, color.Yellow, color.Black).Should().Be((0.0, 0.91, 0.76, 0.0));
        DocumentColor.Parse("spot(Gold, 1, cmyk(0, 0.2, 0.6, 0.2))").SpotName.Should().Be("Gold");
    }

    [Theory]
    [InlineData("")]
    [InlineData("#12345")]
    [InlineData("cmyk(0, 0, 0)")]
    [InlineData("cmyk(0, 0, 0, 1.5)")]
    [InlineData("cmyk(0, 0, 0, NaN)")]
    [InlineData("spot(, 1, cmyk(0, 0, 0, 1))")]
    [InlineData("spot(Gold, 2, cmyk(0, 0, 0, 1))")]
    [InlineData("spot(Gold, 1)")]
    public void What_is_not_a_colour_is_refused_with_the_reason(string value)
    {
        DocumentColor.TryParse(value, out _).Should().BeFalse();
        Assert.Throws<FormatException>(() => DocumentColor.Parse(value));
    }

    [Fact]
    public void A_component_outside_0_to_1_is_refused_by_the_factories()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DocumentColor.FromRgb(0, 1.2, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => DocumentColor.FromCmyk(-0.1, 0, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => DocumentColor.FromSpot("Gold", 1.5, 0, 0, 0, 0));
        Assert.Throws<ArgumentException>(() => DocumentColor.FromSpot(" ", 1, 0, 0, 0, 0));
    }
}
