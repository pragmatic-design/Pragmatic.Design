using System.Globalization;
using System.Text.Json;
using Pragmatic.Pdf;
using Xunit;
using Xunit.Abstractions;

namespace Pragmatic.Documents.Pdf.Conformance.Tests;

/// <summary>
///     The characters positioned extraction gives, checked against PyMuPDF (MuPDF) in the pinned image on files of four
///     producers: Typst, PDFsharp, this library's writer, and a page PyMuPDF wrote with a standard font it does not embed.
///     Every visible character must have its counterpart with the same text, its origin and its left and right edges within
///     <see cref="Points" />. The top and bottom edges are compared in ems of the font size, within what each file states:
///     where they sit is a convention, not a measurement. This library takes them from the font descriptor's /Ascent and
///     /Descent, or a standard font's AFM metrics; MuPDF from the font program it draws with, which for a standard font that
///     is not embedded is its own substitute. MuPDF's text also includes what annotations draw, which is removed before it
///     reads, since positioned extraction reads the page's content only.
/// </summary>
[Collection(PyHankoCollection.Name)]
public class PyMuPdfCharacterBoxTests(PyHankoFixture pyHanko, ITestOutputHelper output)
{
    /// <summary>How far an origin or a left or right edge may be from MuPDF's, in points.</summary>
    private const double Points = 0.25;

    [Theory]
    [InlineData("typst-1000.pdf", 1, 0.06)]
    [InlineData("migradoc-1000.pdf", 1, 0.2)]
    [InlineData("sample-ascii.pdf", 1, 0.01)]
    [InlineData("form-pymupdf.pdf", 1, 0.37)]
    public async Task Character_boxes_match_pymupdfs(string file, int page, double ems)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", file));
        var ours = PdfDocument.Open(bytes).Value.ExtractPageText(page).Value.Characters.Where(c => !string.IsNullOrWhiteSpace(c.Text)).ToList();
        var read = await pyHanko.ExtractionAsync("chars", ["{file.pdf}", page.ToString(CultureInfo.InvariantCulture)], ("file.pdf", bytes));
        var theirs = read.GetProperty("chars").EnumerateArray().Select(Theirs).Where(c => !string.IsNullOrWhiteSpace(c.Text)).ToList();

        var used = new bool[theirs.Count];
        double origin = 0, horizontal = 0, vertical = 0;
        var unmatched = new List<string>();
        foreach (var character in ours)
        {
            var best = -1;
            var distance = double.MaxValue;
            for (var i = 0; i < theirs.Count; i++)
            {
                if (used[i] || theirs[i].Text != character.Text)
                    continue;
                var d = Math.Max(Math.Abs(theirs[i].X - character.OriginX), Math.Abs(theirs[i].Y - character.OriginY));
                if (d < distance)
                    (best, distance) = (i, d);
            }

            if (best < 0 || distance > Points)
            {
                unmatched.Add($"'{character.Text}' at ({character.OriginX:0.##}, {character.OriginY:0.##})");
                continue;
            }

            used[best] = true;
            var match = theirs[best];
            origin = Math.Max(origin, distance);
            horizontal = Math.Max(horizontal, Math.Max(Math.Abs(match.Left - character.Box.Left), Math.Abs(match.Right - character.Box.Right)));
            var size = Math.Max(character.FontSize, 1e-6);
            vertical = Math.Max(vertical, Math.Max(Math.Abs(match.Bottom - character.Box.Bottom), Math.Abs(match.Top - character.Box.Top)) / size);
        }

        output.WriteLine($"{file}: ours {ours.Count}, theirs {theirs.Count}, unmatched {unmatched.Count}; origin {origin:0.####}, horizontal {horizontal:0.####}, vertical {vertical:0.####}");
        foreach (var line in unmatched.Take(20))
            output.WriteLine("  unmatched " + line);
        foreach (var (c, i) in theirs.Select((c, i) => (c, i)).Where(p => !used[p.i]).Take(60))
            output.WriteLine($"  only theirs '{c.Text}' at ({c.X:0.##}, {c.Y:0.##}) #{i}");
        Assert.Empty(unmatched);
        Assert.Equal(ours.Count, theirs.Count);
        Assert.InRange(horizontal, 0, Points);
        Assert.InRange(vertical, 0, ems);
    }

    private static (string Text, double Left, double Bottom, double Right, double Top, double X, double Y) Theirs(JsonElement c) =>
        (c.GetProperty("c").GetString()!, c.GetProperty("left").GetDouble(), c.GetProperty("bottom").GetDouble(), c.GetProperty("right").GetDouble(),
            c.GetProperty("top").GetDouble(), c.GetProperty("x").GetDouble(), c.GetProperty("y").GetDouble());
}
