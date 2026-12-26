using Pragmatic.Documents.Model;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;
using ZXing;
using ZXing.Common;

namespace Pragmatic.Documents.Pdf.Tests;

/// <summary>
///     A <see cref="BarcodeNode" /> is drawn by the renderer itself, as vector shapes, from its value alone: the caller
///     passes no picture of it. What comes out is checked where it matters, by an independent decoder (ZXing.Net)
///     reading the code back from an independent raster of the page (PDFium).
/// </summary>
public sealed class ABarcodeIsDrawnWithoutAResourceTests
{
    private const int DotsPerInch = 300;

    [Theory]
    [InlineData("https://pragmaticdesign.net/orders?id=42", BarcodeType.QrCode, BarcodeFormat.QR_CODE)]
    [InlineData("ORDER-2026-000042", BarcodeType.Code128, BarcodeFormat.CODE_128)]
    [InlineData("HELLO 39", BarcodeType.Code39, BarcodeFormat.CODE_39)]
    [InlineData("4006381333931", BarcodeType.Ean13, BarcodeFormat.EAN_13)]
    [InlineData("96385074", BarcodeType.Ean8, BarcodeFormat.EAN_8)]
    public void Render_ABarcodeAndNoResources_TheDecoderReadsTheValueBack(string value, BarcodeType type, BarcodeFormat format)
    {
        var model = new DocumentBuilder().Page(p => p.Barcode(value, type)).Build();

        var page = PdfPageRasterizer.Render(PdfRenderer.Render(model), 0, DotsPerInch);

        Read(page, format).Should().Be(value);
    }

    [Fact]
    public void Render_ALongQrCode_TheDecoderReadsItBack()
    {
        // Version 10 or above: the data is split over two groups of blocks, the part of the encoder a short text never reaches.
        var text = string.Concat(Enumerable.Repeat("Pragmatic.Pdf ", 40)).Trim();
        var model = new DocumentBuilder().Page(p => p.Add(new BarcodeNode { Value = text, Type = BarcodeType.QrCode, Width = 80, Height = 80 })).Build();

        var page = PdfPageRasterizer.Render(PdfRenderer.Render(model), 0, DotsPerInch);

        Pragmatic.Imaging.Codecs.Barcodes.QrCode.Encode(text).Version.Should().BeGreaterThanOrEqualTo(10);
        Read(page, BarcodeFormat.QR_CODE).Should().Be(text);
    }

    private static string? Read(RgbaImage page, BarcodeFormat format)
    {
        var reader = new BarcodeReaderGeneric
        {
            Options = new DecodingOptions { PossibleFormats = [format], TryHarder = true },
            AutoRotate = false,
        };
        var source = new RGBLuminanceSource(page.Pixels, page.Width, page.Height, RGBLuminanceSource.BitmapFormat.RGBA32);
        return reader.Decode(source)?.Text;
    }
}
