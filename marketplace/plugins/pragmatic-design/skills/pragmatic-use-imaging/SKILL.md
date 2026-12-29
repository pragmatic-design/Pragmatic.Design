---
name: pragmatic-use-imaging
description: Use when the app makes thumbnails, converts or resizes uploads, strips metadata, applies filters, draws SVG to pixels or renders QR codes (Pragmatic.Imaging, AOT-friendly, managed, no ImageSharp or SkiaSharp).
---

# Pragmatic Use Imaging

**Covers:** Server-side image processing with Pragmatic.Imaging: decode and encode PNG, JPEG, WebP, AVIF, GIF, BMP, TIFF, ICO, TGA, PBM/PGM/PPM, QOI; SVG drawn to pixels; resize, thumbnail, crop, rotate; filters, QR codes, EXIF orientation and stripping, upload limits. AOT-friendly, no ImageSharp or SkiaSharp.

`Pragmatic.Imaging` is a small image pipeline: PNG, JPEG, WebP, AVIF, GIF, BMP, TIFF, ICO, TGA, PNM, QOI,
JPEG 2000 (read; not in 1.0.0-alpha.7), SVG (read), every operation and QR codes run on its managed engine (`Pragmatic.Imaging.Codecs`), and the
package carries no native library: a file of any other format is refused with `ImagingError.DecodeFailed`.
Not in 1.0.0-alpha.7, which still ships a Rust library (built on the `image` crate) for those files, and
encodes AVIF through it, at its default quality, and does not decode it. It gives server-side .NET code a predictable, AOT-friendly image pipeline
without a heavy managed dependency. The core APIs are **static or fluent**, with no DI required.

## When to use

- Thumbnailing / resizing / format-converting user uploads or stored images.
- Stripping EXIF metadata (privacy): a JPEG or PNG keeps its pixels byte for byte.
- Inspecting an upload's dimensions/format cheaply **before** a full decode.
- Applying filters (grayscale, blur, sharpen, brightness, contrast).
- Generating QR code PNGs.
- Rendering an SVG (an icon, a logo, a chart) to a PNG at the size needed.

For PDF/DOCX/CSV/XLSX documents use `pragmatic-use-documents` instead; this module is pixels, not pages.

## Package

```bash
dotnet add package Pragmatic.Imaging
```

> **Platform note.** The package is managed code only and runs wherever .NET does, Alpine included: nothing
> to deploy beside its assemblies (the module's `deployment.md`). Not in 1.0.0-alpha.7, whose native library
> (win-x64, linux-x64 with glibc, osx-arm64) serves AVIF encoding and the files the managed engine does not
> recognise, and fails at its first use with `DllNotFoundException` where it is missing.

## Core entry points

| Type | Shape | Use for |
|------|-------|---------|
| `ImagePipeline` | fluent, `IDisposable` | multi-step transforms (load → transform → encode) |
| `ImageConverter` | static one-liners | single-op convert/resize/thumbnail/strip-exif |
| `ImageBatch` | **static** | many images with bounded concurrency |
| `ImageInfo` | `readonly record struct` | header-only dimensions/format (no full decode) |
| `QrCode` | static | QR code PNG generation |
| `ImagingOptions` | record | upload safety limits |

## Fluent pipeline

Load once, chain transforms, encode. **Always `using`**: the pipeline owns its pixels in native memory.
`Encode` does *not* dispose the pipeline, so you can encode several formats from one state. A JPEG or PNG
loads **upright**: its EXIF orientation is applied, and `Width`/`Height` are the shown size.

```csharp
using Pragmatic.Imaging;

using var pipeline = ImagePipeline.Load(imageBytes, ImagingOptions.Strict);

pipeline
    .Thumbnail(1200, 800)          // aspect-preserving, never upscales by default
    .Grayscale()
    .Sharpen(sigma: 1.2f);

byte[] jpeg = pipeline.Encode(ImageFormat.Jpeg, quality: 85);
byte[] webp = pipeline.Encode(ImageFormat.WebP);   // still valid: encode again
```

Transforms: `Resize(w,h,filter)`, `Thumbnail(maxW,maxH,filter,allowUpscale)`, `Crop(x,y,w,h)`,
`Rotate(90|180|270)`, `FlipHorizontal()`, `FlipVertical()`.
Filters: `Grayscale()`, `Blur(sigma)`, `Sharpen(sigma,threshold)`, `Brightness(-255..255)`, `Contrast(-100..100)`.
`ResizeFilter`: `Nearest`, `Triangle`, `CatmullRom`, `Gaussian`, `Lanczos3` (default).

> **`quality` applies to JPEG, WebP and AVIF** (AVIF's not in 1.0.0-alpha.7, which writes it at the native
> library's default). WebP is written lossy at it, as SkiaSharp writes it; lossless WebP is
> `EncodeWebP(WebPEncoding.Lossless)`. PNG/BMP/TIFF/GIF are lossless/paletted; `quality` is ignored for them.
> An AVIF of 10 or 12 bits, with film grain, or animated with no still image is refused on load.

## One-liners

```csharp
byte[] thumb = await ImageConverter.ThumbnailAsync(bytes, maxWidth: 400, maxHeight: 400,
                                                   format: ImageFormat.Jpeg, quality: 90);
byte[] webp  = await ImageConverter.ConvertAsync(bytes, ImageFormat.WebP);
byte[] fixed = ImageConverter.Resize(bytes, 1024, 768);
byte[] clean = ImageConverter.StripExif(bytes);   // drop EXIF/XMP; JPEG/PNG not re-encoded, orientation kept
```

## Inspect before decoding (upload validation)

```csharp
await using var upload = file.OpenReadStream();                   // IFormFile: buffered, seekable
var info = await ImageInfo.FromStreamAsync(upload, maxBytes: 65_536, ct: ct);  // header only
if (info.Format is not (ImageFormat.Jpeg or ImageFormat.Png or ImageFormat.WebP))
    return BadRequest("Unsupported format");

upload.Position = 0;   // rewind before Load
```

⚠️ Not on `Request.Body` directly: `FromStream` reads synchronously, which Kestrel refuses by default,
and the raw body cannot be rewound without `Request.EnableBuffering()`.

## Safety limits for untrusted input

Pass `ImagingOptions` whenever the bytes come from a user. Limits are enforced **from the header,
before the full decode**, so decompression bombs are rejected cheaply.

```csharp
using var pipe = ImagePipeline.Load(upload, new ImagingOptions
{
    MaxInputBytes  = 20 * 1024 * 1024,   // encoded-size cap
    MaxMegapixels  = 25,                 // decoded-megapixel cap
    MaxWidth       = 4096,               // per-dimension cap (0 = unlimited)
    MaxHeight      = 4096,
    AllowedFormats = [ImageFormat.Jpeg, ImageFormat.Png, ImageFormat.WebP],  // null = any; fail-closed allow-list
});
```

Presets: `ImagingOptions.Strict` (20 MB / 25 MP, user uploads), `.Default` (100 MB / 100 MP),
`.Relaxed` (500 MB / 500 MP, trusted batch). Add `MaxWidth`/`MaxHeight`/`AllowedFormats` on top for
untrusted input.

## Batch processing

`ImageBatch` is **static** and takes `IReadOnlyList<byte[]>`:

```csharp
byte[][] thumbs = await ImageBatch.ThumbnailsAsync(images, 256, 256, ImageFormat.WebP, maxConcurrency: 4);

byte[][] custom = await ImageBatch.ProcessAsync(images, data =>
{
    using var pipe = ImagePipeline.Load(data.Span);
    pipe.Grayscale().Thumbnail(200, 200);
    return pipe.Encode(ImageFormat.Png);
}, maxConcurrency: 4);   // 0 → Environment.ProcessorCount / 2
```

A failed item throws `ImageBatchItemException` (carrying `Index`); awaiting the batch surfaces the
first failure.

## QR codes

```csharp
byte[] qr = QrCode.GeneratePng("https://example.com/pay/INV-2026-0001", moduleSize: 8, margin: 2);
QrCode.GeneratePng("payload", output: stream);
QrCode.GeneratePng("INV-2026-0001", errorCorrection: QrErrorCorrection.H); // in Pragmatic.Imaging.Codecs.Barcodes
```

Always PNG, black on white. Error correction L, M (default), Q or H. The UTF-8 text is split into numeric,
alphanumeric and byte segments, so digits and upper-case text fit a smaller symbol: at level M up to 2,331 bytes,
3,391 upper-case characters or 5,596 digits. No colour or logo.

## Error handling

Imaging-pipeline failures throw `ImagingException`; branch on `Reason`:

```csharp
try
{
    using var pipe = ImagePipeline.Load(upload, ImagingOptions.Strict);
}
catch (ImagingException ex) when (ex.Reason is ImagingError.MaxMegapixelsExceeded
                                            or ImagingError.FormatNotAllowed)
{
    return BadRequest("Rejected: " + ex.Message);
}
```

`ImagingError`: `DecodeFailed`, `EncodeFailed`, `UnsupportedFormat`, `InputTooLarge`,
`MaxWidthExceeded`, `MaxHeightExceeded`, `MaxMegapixelsExceeded`, `FormatNotAllowed`, `InvalidMetadata`
(1.0.0-alpha.7 also has `NativeError`, the native library's unclassified failure).
**Argument-shape mistakes** (zero dimension, out-of-bounds crop, non-quarter-turn rotate, a negative
blur sigma, empty or too-long QR text, a QR rendered past 8192 px a side) throw `ArgumentException`, not
`ImagingException` (in 1.0.0-alpha.7 the oversized QR is an `ImagingException`).

## Optional DI

The static/fluent APIs need no DI. `AddPragmaticImaging(options?)` registers an `ImagingOptions`
singleton, for code that prefers to resolve its options. (In 1.0.0-alpha.7 the module also installs a
hardened DLL-import resolver for its native library at load; on `main` there is no native library.)

```csharp
services.AddPragmaticImaging(ImagingOptions.Strict);   // in an IStartupStep, or app.Services in RunAsync
```

## Gotchas

- **Dispose the pipeline** (`using`): it owns native memory the GC can't reclaim promptly.
- **Not thread-safe**: one `ImagePipeline` per thread/task. `ImageInfo`/`QrCode`/`ImageConverter`/`ImageBatch` are safe (each opens its own pipeline).
- **`Load(Stream)` drains the stream**: rewind if you need to re-read.
- **EXIF orientation is applied on load for JPEG and PNG**: a portrait phone photo comes out upright.
  ⚠️ **Do not rotate by the tag yourself**: the image is already turned, and a `Rotate(...)` from the tag
  turns it twice. Only JPEG and PNG apply the tag: for WebP, AVIF and TIFF, read it (`ImageMetadata.Read`)
  and rotate. An encode writes no EXIF; `StripExif` keeps the orientation.
- **`Load` reads the first frame** of an animated GIF, WebP or APNG; every frame is `ImageAnimation`'s.
- **An SVG is drawn once, at load**: from then on it is a raster. Load it at the size you need
  (`LoadSvg(svg, w, h)`) rather than at its own and resizing. Nothing outside the file is read: an image, font or
  style sheet it names by file or URL is not drawn; only a `data:` URI image is. Text is drawn in Noto Sans whatever
  `font-family` says, with no shaping; patterns, markers and filters other than `feGaussianBlur` are not drawn.
- **Async methods offload CPU work to the thread pool**; the `CancellationToken` is checked between operations, not during a decode, encode or operation.

## Examples

Complete files in [`examples/`](examples/README.md), copied from the Showcase example application (code
that compiles and that `Showcase.IntegrationTests` exercises) and kept identical to it by the gate: a QR
code generated, loaded, resized and encoded, and returned as a file.

Upload inspection, batch processing and the safety limits beyond `ImagingOptions.Strict` are used by no
tested application yet, so there is no example of them here: the sections above are the reference.
