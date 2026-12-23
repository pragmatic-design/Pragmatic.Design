---
title: "Troubleshooting"
description: "Runtime errors and their fixes."
editUrl: https://github.com/pragmatic-design/Pragmatic.Design/edit/main/Pragmatic.Imaging/docs/troubleshooting.md
sidebar:
  order: 7
---
Runtime errors and their fixes.

---

## Deployment

### "Unable to load DLL 'Pragmatic.Imaging.Native'" or `DllNotFoundException`

The native binary isn't findable. Only a file the managed engine does not recognise needs it: PNG, JPEG (of every kind, CMYK, 12-bit and arithmetic-coded included), WebP, AVIF, BMP, GIF, TIFF, ICO, TGA, PNM, QOI, SVG, the operations and QR codes are managed, so an app that fails here is loading a file of some other format. In order of likelihood:

1. **Wrong RID / unsupported platform.** The NuGet ships `win-x64`, `linux-x64` (glibc) and `osx-arm64`; any other RID needs a locally-built binary. See [native-deployment.md](/modules/imaging/native-deployment/).
2. **Alpine Linux (musl libc).** The native library requires glibc. Use a Debian/Ubuntu image, or build for musl.
3. **Self-contained publish missing the runtime folder.** Run `dotnet publish -r <rid> --self-contained` and check the native binary landed next to your app.
4. **A custom build step excluded `runtimes/`.** Verify with `ls bin/Release/net10.0/runtimes/`.

### `DllNotFoundException` on first request but not in unit tests

Tests run in the project's output folder where the native binary is present. The published artifact may differ: check the publish output contains `Pragmatic.Imaging.Native.dll` (or `libPragmatic.Imaging.Native.so`).

---

## Runtime: `ImagingException.Reason`

Imaging-pipeline failures throw `ImagingException`; branch on `Reason` (`ImagingError`).

### `Reason == DecodeFailed`

The input isn't a valid image in a supported format, or decoded to zero dimensions. Check:
- `ImageInfo.FromBytes(input)` to see what the header identifies
- the input is complete (truncated downloads decode-fail)

### `Reason == InputTooLarge`

The encoded input exceeded `ImagingOptions.MaxInputBytes` (checked before decode). Relax the limit for legitimate large inputs, or reject.

### `Reason == MaxWidthExceeded` / `MaxHeightExceeded` / `MaxMegapixelsExceeded`

The decoded image violates a safety cap (checked from the header, before full decode). Either relax `ImagingOptions`, or log and reject: this is the decompression-bomb guard working.

### `Reason == FormatNotAllowed`

The decoded format isn't in `ImagingOptions.AllowedFormats`. Add the format to the allow-list, or reject the upload.

### `Reason == EncodeFailed` / `UnsupportedFormat`

`UnsupportedFormat`: the requested output is not an encoder target (`ImageFormat.Unknown`). `EncodeFailed`: a BMP, GIF or TIFF is too large for its format. Choose a valid output format.

### `ArgumentException` (not `ImagingException`)

Argument-shape mistakes throw `ArgumentException`:
- `Crop(x, y, w, h)` extends past the image bounds, or a zero dimension
- `Rotate(45)`: only 90/180/270 allowed
- `Resize(0, 0)`: dimensions must be positive
- `Blur(-1f)`, `Sharpen(0f)`: sigma must be a positive, finite number (`0` is allowed for `Blur`, meaning 0.8)
- `QrCode.GeneratePng("")`: empty text, text too long for a QR code at its level (2,331 UTF-8 bytes at the default level M, more for digits or upper-case text), or `moduleSize`/`margin` out of range

The message identifies which argument failed.

### Output file is empty (0 bytes)

- `Encode`/`EncodeTo` write immediately and return the bytes; they don't defer.
- Make sure the output stream isn't closed before `EncodeTo` runs, and is flushed/disposed after.

```csharp
using var pipe = ImagePipeline.Load(bytes);
pipe.Resize(400, 400);
using (var output = File.Create("out.png"))
    pipe.EncodeTo(output, ImageFormat.Png);   // stream disposed after EncodeTo returns
```

### JPEG output looks blocky / low quality

You passed a low `quality`. `50` is visibly degraded for photos; `75` is acceptable; `85` is typical; `95+` is archival.

### A WebP is no longer exact

Expected. `Encode(ImageFormat.WebP, quality)` writes lossy WebP at the quality, as SkiaSharp does; for a file every pixel of which decodes back exactly, call `EncodeWebP(WebPEncoding.Lossless)`. `quality` in `Encode` affects JPEG, WebP and AVIF.

### An AVIF is refused on load

The message names what the file holds that the decoder does not read: a 10 or 12-bit picture, film grain, an alpha in limited range or colour premultiplied by its alpha, matrix coefficients it does not convert, or an image sequence with no still image. See [concepts](/modules/imaging/concepts/#avif).

---

## Memory

### Process RSS keeps growing under load

Check every `ImagePipeline.Load` has a matching `Dispose`. Without disposal, native memory leaks until the .NET finaliser runs, which can be minutes under GC pressure. Look for pipelines stored in fields or captured by long-lived closures without a dispose path.

### `OutOfMemoryException` under high-concurrency load

Too many pipelines alive at once. Cap concurrency with `ImageBatch.ProcessAsync(..., maxConcurrency: 4)` rather than `Task.WhenAll` over hundreds of items. Rule of thumb: one active pipeline holds ~(width × height × 4) bytes native; an 8000×8000 image is ~256 MB.

---

## Performance

### Batch processing slower than sequential

Likely oversubscribed: CPU-bound image work doesn't scale past physical cores. Use `maxConcurrency: Environment.ProcessorCount` (or the default `ProcessorCount / 2`) rather than a large fixed number.

### First call is slow, subsequent calls are fast

The first call JIT-compiles the codecs. Pre-warm at startup if latency matters, with the formats you serve:

```csharp
// In Program.cs startup: compiles the PNG path
_ = ImageInfo.FromBytes(QrCode.GeneratePng("warmup", moduleSize: 1, margin: 0));
```

Under Native AOT there is nothing to compile; the native library still loads on first use.

### `Lanczos3` resize is slow for thumbnails

For small outputs, `CatmullRom` is faster with imperceptible difference:

```csharp
pipe.Thumbnail(200, 200, ResizeFilter.CatmullRom);
```

Reserve `Lanczos3` for hero images and large outputs.

---

## Outputs look wrong

### Image is rotated 90°

The source has an EXIF orientation tag (common from phone cameras). For JPEG and PNG the decoder applies it, so the image loads upright: if yours comes out turned, check that your code does not also rotate by the tag (it would turn it twice). For WebP, AVIF, GIF, BMP and TIFF the tag is not read (the managed WebP decoder returns the image as stored, as the native library did): for those, read it yourself and apply `Rotate(...)`.

### Colours look off

All pixels are assumed sRGB. Wide-gamut sources (P3, AdobeRGB) shift when re-encoded as sRGB. There's no colour-space conversion; transcode to sRGB before the pipeline if needed.

### Transparency becomes black in JPEG output

JPEG has no alpha channel; transparent pixels composite against black. Flatten against a background colour before encoding (not a first-class operation; preprocess elsewhere) or encode to PNG/WebP.

---

## Still stuck?

- The corresponding sample in `samples/Pragmatic.Imaging.Samples/` runs end-to-end and can be diffed against your code.
- File an issue with a minimal reproducer, the RID, and the `ImagingException.Reason` if applicable.
