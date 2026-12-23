---
title: "Architecture and Core Concepts"
description: "`Pragmatic.Imaging` is a small image pipeline for server-side .NET: a managed engine (`Pragmatic.Imaging.Codecs`) for PNG, JPEG, WebP, AVIF, BMP, GIF, TIFF, ICO"
editUrl: https://github.com/pragmatic-design/Pragmatic.Design/edit/main/Pragmatic.Imaging/docs/concepts.md
sidebar:
  order: 1
---
`Pragmatic.Imaging` is a small image pipeline for server-side .NET: a managed engine (`Pragmatic.Imaging.Codecs`) for PNG, JPEG, WebP, AVIF, BMP, GIF, TIFF, ICO, TGA, PNM, QOI, SVG (read) and every operation, and a Rust native library built on the `image` crate, still shipped, for a file the managed engine does not recognise. It exists to give server-side .NET code a small, AOT-friendly, predictable image pipeline without adopting a heavy managed dependency.

---

## The Problem

Server-side image processing in .NET typically means:

- **ImageSharp / SkiaSharp**: capable, but larger dependency surface and non-trivial AOT / trimming story
- **System.Drawing.Common**: dead end on non-Windows, no modern format support
- **Call out to ImageMagick / FFmpeg**: works but adds a spawned-process failure domain

Pragmatic.Imaging takes a different shape: a small, purposeful API over its own codecs for the formats servers actually care about.

## The approach

- **Managed engine**: `Pragmatic.Imaging.Codecs` decodes and encodes PNG and JPEG, decodes WebP (lossless, lossy with alpha, an animation's first frame) to the pixels libwebp reads and encodes it lossless or, by name, lossy, decodes AVIF to the RGB libavif writes and encodes it at a quality, alpha included ([what is not read](#avif)), decodes and encodes BMP, GIF and TIFF as the native library did, and ICO, TGA, PNM and QOI as Pillow reads them, and runs every operation (resize, crop, rotate, flip, filters), with vector paths where they pay. Its operations give the native library's results: exactly for geometry, greyscale, brightness and contrast, within one unit per channel for blur and sharpen; a translucent image is resized, blurred and sharpened premultiplied, so its edges keep their colour where the native library mixed in the colour of its transparent pixels.
- **Native library, for the rest**: only a file whose signature the managed engine does not recognise reaches the Rust library. Every JPEG is decoded managed, CMYK, YCCK, 12-bit and arithmetic-coded included, and a lossless or hierarchical one, which neither engine reads, is refused by the managed decoder.
- **A rasterizer by exact area**: `ImageDrawing.Fill` draws a `VectorPath` by the area of each pixel the path covers, which an accumulation over each row works out exactly (the method of font-rs), where Skia and most libraries sample each pixel on a sub-pixel grid. Curves are cut into lines within `ImageDrawing.CurveTolerance`, a tenth of a pixel. `ImageDrawing.Stroke` fills the outline of a stroke's band: its two edges, the joins on the outside of each turn and, on the inside, the point where the edges cross, so a stroke that does not overlap itself is covered exactly too; where it does overlap itself, the area along the overlap's edges is counted twice. What a shape is painted with is a `Paint`: a colour, a `LinearGradient` or `RadialGradient` mixed in straight sRGB as Skia mixes them, or an `ImagePattern` sampled bilinearly on premultiplied pixels; it composites with an opacity and a blend mode, by the arithmetic `ImagePipeline.Composite` uses. A `ClipMask` holds a path's coverage in 8 bits; drawing through it multiplies each pixel's coverage by the mask's, and `Intersect` nests clips by the product, as Skia's anti-aliased clip does; `Reset` draws a mask again in the memory it holds, so a scene drawn again keeps one. Text is its glyphs' outlines, read once per glyph and kept by the `Font`, placed by their advances and the font's kerning, and filled as one path, so it is covered by exact area as any shape is. The same rasterizer is meant to draw the PDF engine's pages.
- **Controlled native memory**: decoded pixels live in a `PixelBuffer`, native memory from a pool the garbage collector does not move or count, whichever engine decoded them.
- **The file's own depth**: a 16-bit PNG or TIFF stays 16-bit (a float TIFF stays float) through every operation, and PNG and TIFF write it back at 16 bits; the 8-bit formats narrow it at the encode. Files of 8 bits or fewer are 8-bit RGBA throughout.
- **Colour profiles**: a JPEG or PNG with an embedded matrix/TRC ICC profile (Adobe RGB, Display P3, ProPhoto, Rec. 2020) loads as sRGB, relative colorimetric, within ΔE2000 1 of LittleCMS; a profile that is sRGB changes nothing. A grey profile converts a grey PNG or JPEG through its tone curve, also within ΔE2000 1 of LittleCMS, and so does a LUT-based RGB profile (`mft1`, `mft2`, `mAB`) through its relative colorimetric table. A CMYK or YCCK JPEG with a CMYK profile (`mft1`, `mft2`, `mAB` of four inputs) converts its inks through it, within ΔE2000 1 of LittleCMS; without one it becomes RGB uncalibrated. With `ImagingOptions.ColorProfile = ColorProfileHandling.Keep` an RGB profile stays with the pixels and is written back on a JPEG or PNG encode.

```
    ┌──────────────────────────────────────────────────┐
    │   ImagePipeline                                  │
    │   ┌───────────────────────────────────────────┐  │
    │   │ PixelBuffer (pooled native memory)        │  │
    │   └───────────────────────────────────────────┘  │
    │   Resize → Crop → Grayscale → …  (managed)       │
    └──────────────────────────────────────────────────┘
          │ load / encode, by format
          ├──────────────────────────┐
          ▼                          ▼
    Pragmatic.Imaging.Codecs   Pragmatic.Imaging.Native.dll / .so / .dylib
    PNG, JPEG, WebP, AVIF,     a file the managed
    BMP, GIF, TIFF, ICO, TGA,  engine does not recognise
    PNM, QOI, SVG
    (managed)                  (LibraryImport P/Invoke)
```

The native library file is named `Pragmatic.Imaging.Native.dll` on Windows and
`libPragmatic.Imaging.Native.so` / `.dylib` on Linux / macOS: the name the P/Invoke asks for. An
application that reads only files the managed engine recognises never loads it.

---

## The pipeline model

Every multi-step imaging operation goes through `ImagePipeline`. You load once, chain transformations, encode.

```csharp
using var pipeline = ImagePipeline.Load(File.ReadAllBytes("input.jpg"));

var png = pipeline
    .Resize(800, 600)
    .Sharpen(sigma: 1.2f)
    .Grayscale()
    .Encode(ImageFormat.Png);
```

Each method returns the same `ImagePipeline` instance: it's an **in-place builder**, not an immutable chain. You have one pixel buffer for the image: the flips, greyscale, brightness, contrast, `Fill` and `Stroke` change it in place, and the other operations replace it with a new one and give the old one back to the pool. This keeps native memory use predictable.

`Encode`/`EncodeTo` **do not** dispose the pipeline: you can encode the same pipeline state to several formats, or keep transforming afterwards. The pixel buffer goes back to the pool only when you dispose the pipeline (via `using`); a forgotten pipeline holds it until the finaliser runs, so always use `using` or `await using`.

```csharp
using var pipe = ImagePipeline.Load(bytes);
pipe.Thumbnail(400, 400);
var webp = pipe.Encode(ImageFormat.WebP);   // WebP copy
var png  = pipe.Encode(ImageFormat.Png);    // …and a PNG copy; pipe still valid
```

---

## Formats

### Decoders (read)

PNG, JPEG, WebP, GIF (the first frame; every frame of a GIF, WebP or APNG through [`ImageAnimation`](#animation)), BMP, TIFF, ICO and CUR (the largest entry), TGA, PBM/PGM/PPM, QOI, SVG ([drawn](#svg)), AVIF ([8-bit still pictures](#avif)).

### Encoders (write)

PNG, JPEG, WebP, AVIF, GIF (one frame; a GIF, WebP or APNG animation through [`ImageAnimation`](#animation)), BMP, TIFF, ICO (one entry, at most 256 × 256), TGA, PGM/PPM (alpha dropped), QOI: every decodable format can also be encoded, a cursor as an icon, except SVG, which is drawn and not written.

The `quality` argument of `Encode` applies to **JPEG (1–100), WebP and AVIF (0–100)**. WebP is written lossy at it, as SkiaSharp and libwebp write it; lossless WebP is asked for by name, `EncodeWebP(WebPEncoding.Lossless)`. PNG/BMP/TIFF/GIF/ICO/TGA/PNM/QOI are lossless or paletted and ignore `quality`.

### AVIF

An AVIF is decoded to the RGB libavif's `avifdec` writes, to the sample on the reference files (4:2:0 and 4:4:4, with and without an alpha item), with the container's crop, rotation and mirror applied. It is encoded 8-bit 4:2:0 at the quality; an image with a pixel less than opaque gets an alpha item, a monochrome AV1 picture coded at the colour's quantizer, which ImageMagick (libheif) reads back to the sample.

Refused on load, with an `ImagingException` whose message names what it found: 10 and 12-bit pictures; film grain; an alpha in limited range (AVIF requires it full) and colour premultiplied by its alpha (a `prem` reference); matrix coefficients 12, 15, 16 and 17, besides those libavif itself refuses. An image sequence is out of scope: a file with only a `moov` box is refused, and one that also has a still image is read as that image.

---

## Loading

`ImagePipeline.Load` accepts a span, a `byte[]`, or a `Stream`. It decodes the image immediately:

```csharp
using var pipe = ImagePipeline.Load(byteArray);
using var pipe = ImagePipeline.Load(memory.Span);   // zero-copy span overload
using var pipe = ImagePipeline.Load(fileStream);    // reads the whole stream (bounded by MaxInputBytes)
```

- the format is identified at load time (not lazily)
- invalid input fails fast with `ImagingException { Reason = DecodeFailed }`
- once loaded, transformations don't pay the decode cost again
- a JPEG or PNG with an EXIF orientation is loaded the way it is shown: a portrait phone photo, stored sideways with tag 6, comes out upright, and `Width`/`Height` are the shown size. `ImageInfo.FromBytes` reports that size too, so the limits are checked against the image that will exist.

`LoadAsync(ReadOnlyMemory<byte>, ct, options)` and `LoadAsync(Stream, ct, options)` offload the CPU-bound decode to the thread pool.

### What a call holds in memory

- **Decoded pixels:** width × height × 4 bytes of native memory per live pipeline, given back to the pool on dispose. `NativeBufferPool.RentedBytes` (in `Pragmatic.Imaging.Codecs`) counts every byte rented, for a caller that wants to measure it.
- **Encoded input read from a `Stream`:** `Load(Stream)`, `LoadAsync(Stream)` and `ImageInfo.FromStream` read the encoded bytes into a buffer rented from `ArrayPool<byte>.Shared` and return it once decoded. A seekable stream sizes the buffer from its remaining length; otherwise the buffer starts at 80 KB and doubles, up to `MaxInputBytes` (or `maxBytes` for `FromStream`). So the input is held once, for the duration of the decode, and is not a fresh allocation each call.
- **Encoded output:** `EncodeTo(stream)` and `QrCode.GeneratePng(text, stream)` write PNG and JPEG straight into the stream (the other formats from the native encoder's buffer), without a managed copy. `Encode` and `GeneratePng(text)` return a `byte[]`, which is one copy of the encoded image. `EncodeToStreamAsync` goes through `EncodeAsync`, so it makes that copy too.

### Inspecting without decoding

When you only need dimensions and format, use `ImageInfo`: it parses the header instead of decoding the whole image.

```csharp
ImageInfo info = ImageInfo.FromBytes(bytes);
Console.WriteLine($"{info.Format} {info.Width}×{info.Height}");
```

`ImageInfo` is a `readonly record struct(uint Width, uint Height, ImageFormat Format)`.
`ImageInfo.FromStream(stream, maxBytes: 65536)` reads only enough bytes to identify the header, so you can cheaply validate user uploads without a full decode.

---

## Safety limits

Production image endpoints need to resist pathological inputs: 50,000×50,000 "decompression bombs", crafted headers, unexpected formats.

`ImagingOptions` caps what `Load` will accept. Limits are checked **from the header, before the full decode**:

```csharp
var options = new ImagingOptions
{
    MaxInputBytes  = 20 * 1024 * 1024,   // reject encoded input over 20 MB
    MaxMegapixels  = 25,                 // reject decoded images over 25 MP
    MaxWidth       = 8192,               // 0 = unlimited
    MaxHeight      = 8192,               // 0 = unlimited
    AllowedFormats = [ImageFormat.Jpeg, ImageFormat.Png, ImageFormat.WebP],  // null = any
};

using var pipe = ImagePipeline.Load(bytes, options);
```

| Property | Meaning | Default |
|----------|---------|---------|
| `MaxInputBytes` | Encoded input size cap (bytes) | 100 MB |
| `MaxMegapixels` | Decoded megapixel cap | 100 MP |
| `MaxWidth` / `MaxHeight` | Per-dimension pixel caps (`0` = unlimited) | `0` |
| `AllowedFormats` | Fail-closed format allow-list (`null` = any) | `null` |
| `ColorProfile` | An embedded ICC profile converts the pixels to sRGB (`ConvertToSrgb`), or stays with them and is written back on a JPEG or PNG encode (`Keep`) | `ConvertToSrgb` |
| `RenderingIntent` | The intent a profile converts with: `RelativeColorimetric`, `Perceptual`, `Saturation`, `AbsoluteColorimetric` | `RelativeColorimetric` |
| `BlackPointCompensation` | With the relative intent, map the profile's black to sRGB's | `false` |

Three presets are provided: `ImagingOptions.Default`, `ImagingOptions.Strict` (20 MB / 25 MP, for user uploads), `ImagingOptions.Relaxed` (500 MB / 500 MP, for trusted batch work). The presets leave `MaxWidth`/`MaxHeight`/`AllowedFormats` unset; add them for untrusted input.

Violations throw `ImagingException` with a specific `Reason` (see the error model below).

---

## Encoding

`Encode(format, quality)` returns the encoded bytes; `EncodeTo(stream, format, quality)` writes them to a stream. `EncodeAsync` / `EncodeToStreamAsync` offload the work to the thread pool.

```csharp
byte[] jpeg = pipe.Encode(ImageFormat.Jpeg, quality: 85);
pipe.EncodeTo(outStream, ImageFormat.WebP);
await pipe.EncodeToStreamAsync(response.Body, ImageFormat.Png, ct: ct);
```

Quality applies to JPEG only (see [Formats](#formats)).

---

## Animation

`ImagePipeline` holds one image: from an animated file, its first frame. `ImageAnimation` holds every frame of a GIF, an
animated WebP or an APNG, each the whole canvas as it is shown, with its delay, and how many times the file asks to be
played (`PlayCount`, 0 for forever). A PNG that is not animated, like a GIF of one frame, is one frame played once.

```csharp
using var animation = ImageAnimation.Load(gif);
animation.Resize(320, 180);                    // every frame; the frame count, delays and play count stay
byte[] smaller = animation.Encode();           // GIF, a palette per frame
byte[] exact = animation.Encode(ImageFormat.WebP); // or ImageFormat.Png, an APNG: every frame exact
using var poster = animation.Frame(0);         // one frame as an ImagePipeline of its own
```

The three formats count plays differently, and `PlayCount` is the plays: a GIF stores the repeats after the first play,
so a GIF that stores 2 plays 3 times and one that stores none plays once; WebP and APNG store the plays. A GIF is played
at most 65,536 times, a WebP 65,535; more is `EncodeFailed`.

A frame is composed the way browsers compose it: the canvas starts transparent, a GIF frame's transparent colour leaves
what is under it, and a frame disposed to the background is cleared to transparent. Pillow clears a GIF frame to the
file's background colour instead when the frame has no transparent colour; browsers, and this module, do not. A WebP
frame is blended as libwebp's animation decoder blends it, with its integer approximation of "over", and taken as it is
where the frame before it was cleared; an APNG frame that blends over is composed with the PNG specification's "over",
rounded, and one disposed to the previous canvas puts it back. An APNG's default image, an image before the first frame,
is not a frame.

Written, every frame covers the whole canvas and replaces it: a GIF quantized to a palette per frame, a WebP lossless, an
APNG in 8-bit RGB, or RGBA when a frame is not opaque. A delay is written in hundredths of a second in a GIF and to the
millisecond in a WebP or an APNG.

The frames are held composed, so `MaxMegapixels` bounds them together: a 1000 × 1000 GIF of 30 frames is 30 megapixels.
The frames are counted from the file's blocks before any is decoded, and a file over the limit fails with
`MaxMegapixelsExceeded`. GIF, WebP and PNG are read and written as an animation; any other format is
`UnsupportedFormat`.

---

## SVG

An SVG file is a drawing, and loading it draws it. `ImagePipeline.Load` draws it at the size the root asks for, one user
unit to a pixel; `ImagePipeline.LoadSvg(data, width, height)` draws it to fill the size given, sharp at any size, and
holds that size to the limits as any decoded image is held. The size the root asks for is its `width` and `height`; a
percentage, or none, is that share of the `viewBox`, or of 100 without one, and a root with one length and a `viewBox`
keeps the box's aspect ratio. A width or height of zero draws nothing.

```csharp
using var icon = ImagePipeline.LoadSvg(svg, 512, 512);
byte[] png = icon.Encode(ImageFormat.Png);
```

What is drawn is the static subset of SVG: `svg`, `g`, `defs`, `use`, `symbol`, `switch` with `systemLanguage`, `a`;
`rect` with rounded corners, `circle`, `ellipse`, `line`, `polyline`, `polygon` and `path`; fill and stroke with their
opacity, rule, width, caps, joins and dashes; `opacity`, a group's drawn on a layer of its own; `transform` and
`transform-origin`; `viewBox`, `preserveAspectRatio` and `overflow`; `display` and `visibility`; presentation
attributes, the `style` attribute and `<style>` sheets with type, class, id, attribute and child selectors, specificity
and `!important`.

A fill or stroke is a colour or a gradient. `linearGradient` and `radialGradient` take their units, `gradientTransform`,
`spreadMethod` and stops, and the attributes and stops they leave out from the gradient their `href` names; a radial
gradient has SVG 2's focal circle, `fr`, and a focal point outside the end circle makes a cone, with no colour outside
it. A gradient with no stop, or in `objectBoundingBox` units on a shape with no width or no height, draws the paint's
fallback colour, or nothing.

`clip-path` takes a `clipPath`: its shapes, and a `use` of one, filled with their `clip-rule`, their paint, stroke and
opacity ignored; in its units, with its transform, clipped in turn by the `clip-path` it has. `mask` takes a `mask`: its
content's luminance, or its alpha with `mask-type="alpha"`, inside its region, in its units, masked in turn by the
`mask` it has. A clip path or mask that refers back to itself, directly or not, is drawn without that reference. 

`text` and `tspan` are drawn in Noto Sans, the font the package carries for text drawn on an image, bold for a weight above 500:
white space as `xml:space` says, each character placed by the `x`, `y`, `dx`, `dy` and `rotate` lists of its element or
of its ancestors within the text, the font's kerning (unless `font-kerning: none`), `letter-spacing`, `word-spacing`,
and `text-anchor` on each chunk an absolute position starts; filled and stroked as a shape is, a tspan with its own clip
path and mask. There is no shaping: no ligatures, no right-to-left reordering, no vertical text, and `font-family`
chooses nothing, since there is one family. A file in an encoding other than UTF-8 or UTF-16 is read in the one its XML
declaration names.

`filter` takes a `filter` whose primitives are `feGaussianBlur`: on the source graphic, its alpha or an earlier
primitive's `result`, in linear RGB unless `color-interpolation-filters="sRGB"`, inside the filter region in its
units, before the element's clip path and mask. A filter with any other primitive, or with none, and a reference that
names no filter, leave the element undrawn.

`image` draws what its `href` holds when that is a `data:` URI: a PNG, JPEG, GIF, WebP or BMP image, or an SVG file,
gzip-compressed or not, told by its bytes and not its media type, fitted into its viewport by `preserveAspectRatio` and
clipped to it; a missing or `auto` width or height is the image's own. An `href` to a file or a URL is never read, and
the element draws nothing; so does one whose data does not decode.

A CSS shape such as `circle()` in `clip-path` is not drawn, and neither are patterns, markers, filter primitives other
than the blur, text on a path, text decoration and blend modes.

The drawing is held to [resvg's test suite](https://github.com/linebender/resvg-test-suite): every test of its `shapes`,
`structure`, `painting`, `paint-servers`, `masking`, `text` and `filters` directories that uses nothing above, 866 of
1,679, drawn at the size of the suite's image and compared with it by the SSIM of luma and the mean CIEDE2000. Which were left out, and why,
is the `svg` command of `scripts/visual-references.py`.

A file is read within bounds. Nothing outside its bytes is read: no external entity, DTD, style sheet, image or font is
fetched. A gzip-compressed SVG file in a data URI is unpacked up to 16 MiB. Internal entities are expanded up to a million characters, and a file that draws more than
`SvgDecoder.MaxElementsDrawn` elements, counting each one a `use` draws again, or whose layers cover more than
`SvgDecoder.MaxLayerPixels` pixels, each group with an opacity and each element with a clip path, mask or filter taking
one the size of the image, and each embedded image counted at its size before it is decoded, is a decode error rather than a drawing that never ends. An SVG file in a data URI is drawn within what is left of the file that
embeds it, so files nested in each other multiply nothing. SVG is not written: `Encode(ImageFormat.Svg)` is `UnsupportedFormat`. A loaded SVG is a raster from
then on, and every operation applies to it.

---

## Batch processing

`ImageBatch` is a **static** helper for processing many images with bounded concurrency:

```csharp
byte[][] thumbs = await ImageBatch.ThumbnailsAsync(
    images,            // IReadOnlyList<byte[]>
    maxWidth: 256, maxHeight: 256,
    format: ImageFormat.WebP,
    maxConcurrency: 4);   // 0 → Environment.ProcessorCount / 2
```

`ThumbnailsAsync` / `ConvertAsync` cover the common cases; `ProcessAsync(images, operation, maxConcurrency, ct)` runs an arbitrary `Func<ReadOnlyMemory<byte>, byte[]>` per input. A single failed item surfaces as `ImageBatchItemException` (carrying the input `Index`); see [operations.md](/modules/imaging/operations/#batch-processing-imagebatch) for the exact failure semantics.

---

## Thread safety

- `ImagePipeline`: **not thread-safe**. One pipeline per thread/task.
- `ImageInfo.FromBytes`, `QrCode.GeneratePng`, `ImageConverter.*`, `ImageBatch.*`: safe to call concurrently (each opens its own pipeline).

Sharing one `ImagePipeline` across threads corrupts its pixel buffer. The pipeline does not synchronise for you.

---

## Error model

Imaging-pipeline failures surface as `ImagingException`, categorised by `Reason` (`ImagingError`):

```csharp
try
{
    using var pipe = ImagePipeline.Load(bytes, ImagingOptions.Strict);
}
catch (ImagingException ex) when (ex.Reason == ImagingError.MaxMegapixelsExceeded)
{
    // handle decompression-bomb rejection distinctly
}
```

`ImagingError` values: `NativeError`, `DecodeFailed`, `EncodeFailed`, `UnsupportedFormat`, `InputTooLarge`, `MaxWidthExceeded`, `MaxHeightExceeded`, `MaxMegapixelsExceeded`, `FormatNotAllowed`.

**Argument-shape mistakes throw `ArgumentException`, not `ImagingException`**: a zero `Resize` dimension, an out-of-bounds `Crop`, a `Rotate` that isn't 90/180/270, a negative or non-finite blur sigma (`ArgumentOutOfRangeException`), an empty QR string or one too long for a QR code. Those are programming errors, distinct from runtime imaging failures. Encoding to `ImageFormat.Unknown` throws `ImagingException { Reason = UnsupportedFormat }`.

---

## AOT and trimming

The module is AOT-compatible: no reflection, no dynamic code generation, `LibraryImport`-generated P/Invoke for the native formats. `Pragmatic.Imaging.Codecs` ships a `buildTransitive` targets file that compiles its AVX2 paths in under Native AOT (see the module README). The native library ships as a `runtimes/{rid}/native/` asset in the NuGet; the `Pragmatic.Aot.Codecs` smoke publishes PNG, JPEG, the operations and QR codes Native AOT with no native library next to the binary.

See [native-deployment.md](/modules/imaging/native-deployment/) for platform coverage and self-contained publish.

---

## Related

- [getting-started.md](/modules/imaging/getting-started/): minimal tutorials
- [operations.md](/modules/imaging/operations/): full reference of transform / filter methods
- [native-deployment.md](/modules/imaging/native-deployment/): platform matrix and deployment notes
