---
title: "Pragmatic.Imaging"
description: "Image processing for .NET: a managed engine for PNG, JPEG, WebP, AVIF, BMP, GIF, TIFF, ICO, TGA, PNM, QOI, JPEG 2000 (read), SVG (read) and every operation, man"
editUrl: https://github.com/pragmatic-design/Pragmatic.Design/edit/main/Pragmatic.Imaging/README.md
sidebar:
  order: 0
  label: Overview
---
Image processing for .NET: a managed engine for PNG, JPEG, WebP, AVIF, BMP, GIF, TIFF, ICO, TGA, PNM, QOI, JPEG 2000 (read), SVG (read) and every operation, managed code only: no native library, on any platform.

`Pragmatic.Imaging` is designed for AOT-friendly server-side image work: decode, encode, resize, crop, rotate, filter, inspect, and generate QR codes without pulling in large managed imaging stacks.

## Features

- Decode and encode: PNG, JPEG, WebP, AVIF (8-bit still pictures, alpha included), GIF, BMP, TIFF, ICO (and CUR,
  read), TGA, PBM/PGM/PPM, QOI
- Decode: JPEG 2000, a J2K codestream or a JP2 file; on the benchmark's 4 MP photograph as fast as OpenJPEG lossless,
  faster lossy (`Jpeg2000DecodeBenchmarks`), holding less memory than OpenJPEG
  ([measured](#jpeg-2000-memory-against-openjpeg))
- SVG drawn to pixels at the size it asks for or any other (`ImagePipeline.LoadSvg`): shapes and paths, fills and
  strokes in a colour or a gradient, opacity, clip paths and masks, `use` and `symbol`, nested viewports, CSS, text in
  Noto Sans, Gaussian blur, images from data URIs; nothing outside the file is ever read
- Animated GIF, WebP and PNG (APNG): every frame, composed on the canvas as browsers show it, with its delay and the
  play count; resized frame by frame and written back in any of the three (`ImageAnimation`)
- Indexed PNG (PNG8) of at most 256 colours: lossless for an image that has no more, quantized and optionally dithered
  for one that does
- Transform: resize, thumbnail, crop, rotate, flip
- Filters: grayscale, blur, sharpen (an unsharp mask with an amount), brightness, contrast; a convolution with any
  kernel, the median, and Sobel's edges, checked against SciPy and scikit-image
- Colour: saturate, hue rotate, sepia, invert and tint, the CSS Filter Effects matrices, checked against Skia's
- Tone: gamma, levels, curves (monotone, as SciPy's PCHIP) and threshold, checked against NumPy and SciPy
- Geometry: rotation by any angle, affine and perspective transforms (bilinear, premultiplied, checked against
  scikit-image's `warp`), padding and trimming a uniform border (checked against Pillow), and smart crop by attention or
  entropy to a size or an aspect ratio (checked against libvips)
- Analysis: histograms (checked against NumPy), dominant colours, and perceptual and difference hashes with a distance,
  as the ImageHash package computes them, for finding near-duplicate uploads; BlurHash and ThumbHash placeholders, encoded
  and decoded as their reference implementations do
- Composition: one image over another with an opacity and a blend mode (normal, multiply, screen, overlay, darken,
  lighten), a luma mask, and an image watermark anchored or tiled, checked against Skia's
- Drawing: a `VectorPath` of lines, quadratic and cubic Béziers, SVG elliptical arcs, rectangles and ellipses, with an
  affine transform, filled under the non-zero or even-odd rule, or stroked with a width, miter, round or bevel joins,
  butt, round or square caps, and dashes. The paint is a colour, a linear or radial gradient (pad, repeat or reflect) or
  a repeated image, with an opacity and a blend mode, through an anti-aliased `ClipMask` that nests. Each pixel takes
  the exact area the shape covers in it, not a sample of it; curves are drawn within a tenth of a pixel. Checked against
  the exact area of each pixel and against Skia's fills, strokes, shaders and clips. Where a stroke overlaps itself, the
  pixels along the overlap's edges count it twice (#1098)
- Text: lines in any TrueType or OpenType font (TrueType or CFF outlines), or in Noto Sans, which the package carries,
  aligned left, centre or right, kerned, with line spacing; drawn with any paint, and as a watermark anchored or tiled.
  No shaping yet: no ligatures, right-to-left or complex scripts (#1005)
- QR code generation: numeric, alphanumeric and byte segments in the fewest bits, error correction L, M, Q or H
- EXIF orientation applied on load: a portrait phone photo comes out upright
- Metadata stripping without re-encoding for JPEG, PNG, WebP and TIFF, to a declared set (orientation, copyright,
  colour profile)
- EXIF and XMP reading from JPEG, PNG, WebP and TIFF, and IPTC from JPEG, PNG and TIFF, typed for the common tags,
  without decoding the pixels
- EXIF, XMP and IPTC editing and GPS removal for JPEG, PNG and TIFF, EXIF and XMP for WebP, the compressed image data
  untouched
- Batch processing with bounded concurrency
- Safety limits through `ImagingOptions`, checked from the header before any pixel is allocated

### What the managed engine reads and writes

| | Managed (`Pragmatic.Imaging.Codecs`) |
|---|---|
| PNG, JPEG: header, decode, encode (a JPEG decoded baseline, extended or progressive, Huffman or arithmetic-coded, 8 or 12-bit rounded to 8, grey, YCbCr, RGB, CMYK or YCCK, the colour space read from the markers as libjpeg reads it; a lossless or hierarchical one is refused) | yes |
| WebP: header, decode (lossless, lossy, alpha, an animation's first frame) | yes |
| WebP: encode, lossless, and lossy with `EncodeWebP` | yes |
| BMP: header, decode (1 to 8-bit palettes, RLE8, RLE4, 16, 24 and 32-bit, bitfields), encode (32-bit with alpha) | yes |
| GIF: header, decode (the first frame on its logical screen), encode (an exact table up to 256 colours, Wu's palette over more) | yes |
| GIF animation: every frame composed (disposal, transparency, interlace), delays, play count; encode with a palette per frame | yes |
| WebP animation: every frame composed (blend and disposal as libwebp's decoder does them), durations, play count; encode lossless | yes |
| APNG: every frame composed (blend over or source, disposal to background or previous, the default image left out), delays, play count; encode exactly | yes |
| TIFF: header, decode (the first image: strips and tiles, chunky and planar; uncompressed, PackBits, LZW, Deflate, JPEG, Group 4; 1, 8, 16-bit grey, 8 and 16-bit RGB and RGBA, 32-bit float RGB and RGBA, CMYK), encode (8 or 16-bit RGBA, uncompressed) | yes |
| ICO and CUR: header, decode (the largest entry, PNG or bitmap: 1, 4, 8, 24 and 32-bit with the AND mask), encode (an icon of one entry: a 32-bit bitmap with its mask below 256 pixels, a PNG at 256) | yes |
| TGA: header, decode (colour-mapped, true colour and grey, uncompressed and run-length, any origin; 15, 16, 24 and 32-bit, a 16-bit pixel's top bit as alpha only when the descriptor names an alpha bit), encode (run-length, 24-bit, or 32 with alpha) | yes |
| PBM, PGM, PPM: header, decode (plain and binary, any maxval; above 255 kept at 16 bits), encode (binary PGM or PPM, 8 or 16-bit, without alpha) | yes |
| QOI: header, decode, encode (the reference encoder's bytes) | yes |
| JPEG 2000: header, decode (J2K codestreams and JP2 files: both wavelets, tiles and tile-parts, precincts, quality layers, every progression order and progression changes, packed packet headers, regions of interest, subsampled and signed components, palettes, sYCC, an opacity channel; precision above 8 bits kept at 16), held to OpenJPEG 2.5.4 and, by hand, to ITU-T T.803 class 1; not written | yes |
| SVG: size, drawing (the static subset: structure, shapes and paths, fill and stroke in a colour or a gradient, opacity, clip paths, masks, CSS, text in Noto Sans, Gaussian blur, images from data URIs; patterns, markers and other filters not yet), held to resvg's test suite; not written | yes |
| AVIF: header (the ISOBMFF container: the primary image's size, its AV1 configuration, bit depth and colour, its items, EXIF and XMP) | yes |
| AVIF: decode (8-bit 4:2:0, 4:2:2, 4:4:4 and grey, the AV1 loop filters, the container's crop, rotation and mirror, an alpha item), encode (8-bit 4:2:0 at a quality, an alpha item for a translucent image); [what is not read](#avif) | yes |
| Resize, thumbnail, crop, rotate, flip, filters | yes, whatever format was loaded |
| QR codes, `StripExif` for JPEG and PNG | yes |

The decoder is chosen per file, from its signature; a file of none of these formats is refused with
`ImagingError.DecodeFailed`. Until #991 the module shipped a Rust library, built on the `image` crate, for
those files; it is gone, and its outputs stay in the tests the managed engine is held to.
The operations give the native library's results: exactly for the geometric operations, greyscale,
brightness and contrast, within one unit per channel for blur and sharpen. Resizing, blur and sharpen
differ on purpose on a translucent image, which they process premultiplied so its edges keep their
colour (the native library mixes in the colour of the transparent pixels); on an opaque one they give
the native library's result.

## Installation

```bash
dotnet add package Pragmatic.Imaging
```

## Quick Start

### Fluent pipeline

```csharp
using Pragmatic.Imaging;

using var pipeline = ImagePipeline.Load(imageBytes, ImagingOptions.Strict);

var jpeg = pipeline
    .Thumbnail(1200, 800)
    .Grayscale()
    .Encode(ImageFormat.Jpeg, quality: 85);
```

When the thumbnail is all you need, `ImagePipeline.LoadThumbnail(imageBytes, 1200, 800)` loads it directly: a JPEG
is decoded already reduced, so the whole image never exists in memory ([operations](/modules/imaging/operations/)).

> The `quality` parameter of `Encode` applies to **JPEG, WebP and AVIF**: WebP is written lossy at it, as
> SkiaSharp and libwebp write it; lossless WebP is `EncodeWebP(WebPEncoding.Lossless)`. AVIF takes 0 to 100,
> and a translucent image's alpha is coded at the colour's quantizer. PNG is written at zlib's level 2, the
> smallest file still faster than the native encoder was.

A JPEG keeps the colour of every pixel (4:4:4) from quality 85 up, and averages it over each 2×2 block of
pixels (4:2:0) below. At the same file size, 4:4:4 keeps fine colour edges closer to the source from 85 up,
and 4:2:0 is as close or closer below, with a smaller file. `JpegEncoder.Write` in `Pragmatic.Imaging.Codecs`
takes `ChromaSubsampling.Full` or `ChromaSubsampling.Half` for one at every quality.

The same pixels at the same nominal quality, against SkiaSharp's defaults (`TheEncodersWriteNoLargerThanSkiaSharpTests`
on four photographs; `dotnet run -c Release --project benchmarks/Pragmatic.Imaging.Benchmarks -- sizes` for the table):

| | Against SkiaSharp |
|---|---|
| PNG, `Encode` | 0.91 to 0.98 of its file |
| WebP, `Encode` at 75 | within 0.1% |
| JPEG at 85, 4:2:0 | 0.99 of its file |
| JPEG at 85, the default 4:4:4 | 28% larger on the coffee photograph, 42% on the benchmarks' thumbnail: by choice, for the colour above |
| WebP lossless, `CompressionLevel.SmallestSize` | 0.95 to 0.98 of its file, in 0.63 of its time on the benchmarks' 2 MP image |
| WebP lossless, the default level | 3% to 11% larger, in a twentieth of the time: the encoder of image-webp, the library it replaced |

### Drawing a shape

```csharp
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Drawing;

var badge = new VectorPath()
    .MoveTo(20, 20).LineTo(180, 20)
    .ArcTo(30, 30, 0, largeArc: false, sweep: true, 180, 80)
    .LineTo(20, 80).Close();

var png = pipeline
    .Fill(badge, new Rgba(200, 30, 60, 220))
    .Fill(new VectorPath().AddEllipse(60, 50, 18, 18), Rgba.White, FillRule.EvenOdd)
    .Stroke(badge, Rgba.Black, new StrokeStyle(2) { Join = LineJoin.Round, Dashes = [6, 3] })
    .DrawText("Hello", 100, 58, new TextStyle(Font.DefaultBold, 24) { Alignment = TextAlignment.Center }, Rgba.White)
    .WatermarkText("© Example", new TextStyle(Font.Default, 12), Rgba.White, WatermarkPosition.BottomRight, margin: 8, opacity: 0.6f)
    .Encode(ImageFormat.Png);
```

`Font.FromFile` or `Font.FromBytes` reads any `.ttf` or `.otf`; `ImageDrawing.MeasureText` gives the box a text takes.

Coordinates are pixels with y down, (0, 0) the top-left corner of the top-left pixel.

### Lossy WebP

Lossy WebP is asked for by name, so a call that names no encoding never changes what it writes:

```csharp
var webp = pipeline.EncodeWebP(WebPEncoding.Lossy, quality: 75);
```

`quality` is libwebp's scale, 0 to 100. The file is what libwebp writes at the effort SkiaSharp runs it
at (method 3): on the reference photographs at 50, 75 and 90, SSIM within 0.001 of libwebp's and files
within 0.2% of its size. An image with transparent pixels keeps its alpha exactly beside the frame.

### AVIF

An AVIF is read and written by the managed AV1 codec. A decoded file is the RGB libavif's `avifdec` writes,
to the sample, on the reference files (4:2:0 and 4:4:4, with and without an alpha item), with the container's
crop, rotation and mirror applied. `Encode(ImageFormat.Avif, quality)` writes 8-bit 4:2:0 at the quality,
0 to 100; an image with a pixel less than opaque gets an alpha item, a monochrome AV1 picture coded at the
colour's quantizer, which ImageMagick (libheif) reads back to the sample. The encoder runs every AV1 loop
filter a still picture has: the intra edge filter, deblocking, CDEF with its strengths chosen per 64×64
superblock, and loop restoration with a Wiener or self-guided filter chosen per unit, each choice made on
its error against the source plus the bits it costs.

Not read, each refused on load with an `ImagingException` whose message names it:

- 10 and 12-bit pictures;
- film grain;
- an alpha in limited range (AVIF requires it full), and colour premultiplied by its alpha (a `prem` reference);
- matrix coefficients 12, 15, 16 and 17 (chromaticity-derived and the YCgCo variants that need more than
  8 bits), besides those libavif itself refuses.

An image sequence is out of scope: a file with only a `moov` box is refused, and one that also has a still
image is read as that image. The encoder writes 4:2:0 only.

### One-liner helpers

```csharp
var thumb = await ImageConverter.ThumbnailAsync(
    imageBytes,
    maxWidth: 400,
    maxHeight: 400,
    format: ImageFormat.Jpeg,
    quality: 90);

var info = ImageInfo.FromBytes(imageBytes);
var qr = QrCode.GeneratePng("https://www.pragmaticdesign.net");
```

### Batch processing

```csharp
var converted = await ImageBatch.ConvertAsync(
    images,
    ImageFormat.WebP,
    quality: 80,
    maxConcurrency: 4);
```

## Safety and Limits

Use `ImagingOptions` to protect upload and processing paths:

- `ImagingOptions.Default`
- `ImagingOptions.Strict`
- `ImagingOptions.Relaxed`

These limits guard against oversized inputs and decompression-bomb style payloads by capping input bytes and decoded megapixels.

## Runtime Notes

The package is managed code only: it runs on every platform .NET runs on, with nothing to deploy beside its
assemblies ([deployment.md](/modules/imaging/deployment/)).

## DI

`AddPragmaticImaging()` exists as an extension point for future configuration. The main APIs today are static or fluent and do not require DI.

## Architecture

```text
C# API -> Engine/ (routes by format)
            ├── PNG, JPEG, WebP, AVIF, BMP, GIF, TIFF, ICO, TGA, PNM, QOI, JPEG 2000, SVG, operations, QR -> Pragmatic.Imaging.Codecs (managed)
            └── a file none of them recognises -> ImagingException (DecodeFailed)
```

A decoded file's pixels sit in a `PixelBuffer` (native memory from a pool, not the
managed heap) and every operation after the load runs managed.

### Pixel formats and depth

A `PixelBuffer` has a `PixelFormat`: `Rgba8` (the default), `Rgba16`, `RgbaFloat`, `Rgb8`, `Rgb16`,
`Gray8` or `Gray16`. A file decodes at its own depth and keeps it to the end:

- a 16-bit PNG or TIFF decodes to `Rgba16`, `Rgb16` or `Gray16` (RGBA when the file has alpha or a
  transparent colour key), a float TIFF to `RgbaFloat`, a PGM or PPM whose maxval is above 255 to `Gray16` or
  `Rgb16`; every file of 8 bits or fewer decodes to `Rgba8`;
- every operation takes every format and returns the format it was given;
- PNG and TIFF write a deep buffer at 16 bits, PGM and PPM a grey or colour one; JPEG, WebP, BMP, GIF, ICO, TGA, QOI
  and AVIF, which have no deeper form
  here, narrow it to 8 bits at the encode, each 16-bit sample to `round(v × 255 / 65535)`, the native
  library's conversion.

So a 16-bit PNG cropped and saved as PNG comes out with every sample it had.
`PixelConversion.ToRgba8` and `ToRgba16` convert a buffer when code of your own needs one layout.

### Colour profiles

A JPEG or PNG with an embedded ICC profile (`APP2 ICC_PROFILE`, `iCCP`) loads as sRGB: a photograph in Adobe RGB,
Display P3, ProPhoto or Rec. 2020 shows the colours its profile describes, not its raw numbers read as sRGB. The
conversion is the relative colorimetric one, matched against LittleCMS within ΔE2000 1. A profile that is sRGB in
all but name changes nothing and costs nothing. A broken profile is ignored, and the image reads as sRGB.

To keep the file's colour space instead, load with `ColorProfileHandling.Keep`:

```csharp
var options = new ImagingOptions { ColorProfile = ColorProfileHandling.Keep };
using var pipeline = ImagePipeline.Load(adobeRgbJpeg, options);
var jpeg = pipeline.Thumbnail(1200, 800).Encode(ImageFormat.Jpeg); // still Adobe RGB, its profile embedded
```

The pixels stay as stored and an RGB profile stays with them: a JPEG or PNG encode writes it back byte for byte
(`APP2` segments, split when it needs more than one; `iCCP`), and a format that cannot carry it here (WebP, BMP, GIF,
TIFF, AVIF) is written from a copy converted to sRGB, so its colours are still right. A profile that is not RGB is not
kept: the image loads as it does by default.

Today the conversion covers the matrix/TRC profiles, which is what RGB photographs carry, and grey profiles (a grey
PNG or JPEG through its `kTRC` curve), and LUT-based RGB profiles (`mft1`, `mft2` and `mAB`, Lab or XYZ connection
space), all within ΔE2000 1 of LittleCMS. A profile with both a table and a matrix converts through the table, as
LittleCMS does. A CMYK or YCCK JPEG with a CMYK profile (`mft1`, `mft2` or `mAB` of four inputs) converts its inks
through the profile, sampled on LittleCMS's 17-point grid, within ΔE2000 1 of LittleCMS; without a profile it becomes
RGB uncalibrated, ink times black as Skia does. The CMYK conversion builds that grid at each load, about 13 ms and a
megabyte on the machine it was measured on: small next to a photograph's decode, large next to a thumbnail-sized file's.
`IccProfile`, `EmbeddedProfiles` and `SrgbConversion` in `Pragmatic.Imaging.Codecs.Color` are the engine.

The intent is the relative colorimetric one unless you ask for another:

```csharp
var options = new ImagingOptions
{
    RenderingIntent = RenderingIntent.Perceptual, // or Saturation, AbsoluteColorimetric
    BlackPointCompensation = true,                // with the relative intent: shadows mapped to sRGB's black
};
```

They behave as LittleCMS 2.19's toward its sRGB:
- **Perceptual and saturation** read the profile's `A2B0` and `A2B2` tables, or `A2B0` when the profile has no table of
  its own for the intent, and always compensate the black point.
- **Absolute** keeps the source medium's white: a scan of yellowed paper stays yellowed. A version 2 display profile's
  white is D50, so there it is the relative intent.
- **Black-point compensation**, off by default, maps the profile's black to sRGB's with the relative intent. A printer's
  CMYK profile takes its black from a round trip, as LittleCMS does: black through its `B2A0` table to inks and back, so
  the black is the one its ink limit allows, not all four inks. Without a `B2A0` it has no black point to compensate.

For a matrix profile, what most photographs carry, perceptual and saturation are the relative intent.

The conversion is not free: on the benchmark's 4 MP JPEG it takes longer than the decode itself
(`ColourProfileBenchmarks`). A file with no profile, or one that is sRGB, pays nothing, and so does a load that keeps
the profile.

### Metadata

`ImageMetadata.Read` reads what a file says about itself without decoding its pixels: today its EXIF, from a JPEG
(APP1), PNG (`eXIf`), WebP (`EXIF`) or TIFF.

```csharp
var exif = ImageMetadata.Read(upload).Exif;
if (exif?.Gps is { } where)
    logger.LogInformation("Taken at {Latitude}, {Longitude}", where.Latitude, where.Longitude);
var camera = $"{exif?.Make} {exif?.Model}, {exif?.ExposureTime} s at f/{exif?.FNumber}, ISO {exif?.Iso}";
```

- **Typed tags:** date taken and its offset, camera, lens, exposure, focal length, GPS position (south, west and below
  sea level negative), orientation, copyright and artist.
- **Raw tags:** every other tag is in `Entries`, with its directory, number, type and value.
- **Unread on purpose:** the maker note is kept as the bytes it is, and the thumbnail IFD1 locates is in `Thumbnail`.
- **Checked against ExifTool:** the values are compared with ExifTool's on its own test images, from ten camera makers
  and three phones.
- **Hostile blocks:** a block larger than `MetadataLimits`, with too many directories or entries, or with a directory loop,
  is refused with `ImagingError.InvalidMetadata`. A damaged one is read as far as it goes.

Its XMP comes the same way, from a JPEG (APP1, with the extended packet a phone spreads across segments), PNG (`iTXt`,
compressed or not), WebP (`XMP `) or TIFF (tag 700); `XmpReader.Read` reads a sidecar `.xmp` file.

```csharp
var xmp = ImageMetadata.Read(upload).Xmp;
var caption = $"{xmp?.Title} by {string.Join(", ", xmp?.Creators ?? [])}, {xmp?.Rights}";
var region = xmp?.Find("http://www.metadataworkinggroup.com/schemas/regions/", "Regions"); // any property, as a tree
```

- **Typed properties:** title, description, rights, creators, keywords, create and modify dates, creator tool, rating,
  label, headline, city, state, country, credit.
- **Every property:** `Properties` holds each as written, a simple value, a structure of fields or an array of items,
  with its namespace, the language of each alternative, and the packet's bytes as stored in `Packet`.
- **Checked against ExifTool:** the packet found is the one ExifTool extracts, byte for byte, and every property is the
  value ExifTool reads, on its own test images and packets: UTF-16 packets, the attribute shorthand, language
  alternatives in arrays, Google's extended packet.
- **Hostile packets:** one declaring a DTD is refused before it is parsed, so no entity is expanded and nothing is
  fetched; one larger than `MetadataLimits.MaximumXmpBytes`, or nesting deeper than `MaximumXmpDepth`, is refused too.
  A packet that is not well-formed XML is damaged, not hostile: `Xmp` is null and the EXIF is still read.
- **Not read:** a node shared between properties with `rdf:nodeID`, which RDF allows and XMP does not.

Its IPTC-IIM, the press agencies' fields, from a JPEG (Photoshop's APP13 resources, across segments), PNG (the
"Raw profile type iptc" text ImageMagick and ExifTool write) or TIFF (tag 33723, or its Photoshop resources);
`IptcReader.Read` reads a block on its own.

```csharp
var iptc = ImageMetadata.Read(upload).Iptc;
var credit = $"{iptc?.ObjectName}: {string.Join(", ", iptc?.Creators ?? [])} / {iptc?.Credit}";
var caption = iptc?.Find(2, 120)?.Text; // any dataset, by record and number
```

- **Typed fields:** object name, caption, headline, creators (by-lines), keywords, copyright, credit, source, city,
  sub-location, state, country and its code, special instructions, date and time created.
- **Every dataset:** `DataSets` holds each as stored, with its record and number, the repeated ones in order.
- **Text:** UTF-8 when the envelope declares it (1:90), else Windows-1252, as ExifTool reads it.
- **Checked against ExifTool:** every dataset, every repetition, on its own test images and on files it wrote: a PNG,
  and text outside ASCII in UTF-8 and in Windows-1252, where the euro sign tells it from ISO 8859-1.
- **Hostile blocks:** a block or the Photoshop resources over `MetadataLimits.MaximumIptcBytes`, a dataset or a PNG
  profile declaring more, or more datasets than `MaximumIptcDataSets`, is refused with `InvalidMetadata`. A damaged
  block is read as far as it goes.
- **Not read:** IPTC kept in a trailer after the image (FotoStation, AFCP); a WebP has no place for it.

A JPEG's, PNG's or WebP's metadata is changed without re-encoding: the file is copied with its EXIF block, XMP packet or
IPTC block replaced, so the compressed image data and every other segment or chunk come out byte for byte. A WebP takes
EXIF and XMP; IPTC has no place in one.

```csharp
// Credit a photo.
var credited = ImageMetadata.EditExif(photo, exif => exif
    .SetText(ExifIfd.Image, ExifTags.Artist, "Ada Lovelace")
    .SetText(ExifIfd.Image, ExifTags.Copyright, "(c) 2026 Ada Lovelace"));

// Caption it.
var captioned = ImageMetadata.EditXmp(credited, xmp => xmp
    .SetAlternative(XmpNamespaces.DublinCore, "title", "Harbour at dawn")
    .SetBag(XmpNamespaces.DublinCore, "subject", ["harbour", "dawn"]));

// File it for the agency: the caption (2:120) and keywords (2:25) in IPTC.
var filed = ImageMetadata.EditIptc(captioned, iptc => iptc
    .SetText(120, "Harbour at dawn")
    .SetTexts(25, ["harbour", "dawn"]));

// Publish an upload without saying where it was taken.
var located = ImageMetadata.RemoveGps(upload);

// Or keep only what the page needs, and nothing about the camera or the place.
var clean = ImageMetadata.Strip(upload, KeptMetadata.Orientation | KeptMetadata.Copyright | KeptMetadata.ColourProfile);
```

- **Editing:** `ExifEditor` holds every tag the file carries; set or remove single tags, a whole directory, or the
  thumbnail. The directory pointers and the thumbnail's offset are the writer's. The block keeps the source's byte
  order, and the maker note stays at its offset, since makers address its inside from the block's start.
- **Editing XMP:** `XmpEditor` edits the packet as it was written: set a text, one language of an alternative, a bag
  or a sequence, or remove a property in whichever form it is written; everything else comes out as it went in. A
  file without XMP gets a new packet. A namespace the packet does not declare takes its usual prefix, or the one
  `DeclareNamespace` names. A JPEG's extended packet is kept.
- **Editing IPTC:** `IptcEditor` holds every dataset the file carries; set a text, a repeated one (keywords, by-lines),
  or remove one. The record versions and the character set are the writer's: text stays Windows-1252 while it fits,
  else the block declares UTF-8 and every text in it is written so. Datasets are written in record and number order.
  A JPEG's other Photoshop resources are kept, and Photoshop's IPTC digest, when there is one, is the new block's. A
  damaged block, or damaged Photoshop resources, are refused rather than cut short.
- **WebP:** the EXIF and XMP chunks go after the image, as the container specification orders them, and the extended
  header's flags say what the file carries. A bare VP8 or VP8L bitstream gains that header, its canvas read from the
  bitstream, only when it is given metadata. The image chunks (VP8, VP8L, ALPH, ANIM, ANMF) are copied byte for byte.
- **TIFF:** the metadata is entries of the first directory, among those that locate the image, and the Exif, GPS and
  interoperability directories they point to; so the directories are written again after the end of the file, and the
  header points at the new first one, which keeps the link to the next page. The image's own entries (size, samples,
  compression, strips or tiles, colour model) and their data are not moved, and neither are the pages after the first.
  The bytes an old directory or a replaced value held are zeroed, unless something kept still points at them: after
  `RemoveGps` no byte of the position survives. `ExifEditor` sees the first directory and, as IFD1, the second page;
  an edit that changes either the image's entries or IFD1 is refused. XMP is tag 700 and IPTC tag 33723, kept in step
  with Photoshop's resources (tag 34377) when they hold it. A strip keeps the image's entries, which are TIFF 6.0's: a
  DNG's own tags (the colour filter pattern, the calibration) are metadata to it. A TIFF has no comments. A BigTIFF is
  refused (`UnsupportedFormat`).
- **Multi-picture files:** a phone's second image (a depth or gain map) is found through an index in an APP2 segment;
  when a segment after the index changes size, the index is corrected so it still points at its images.
- **AFCP trailers:** an AFCP trailer after the image gives its records (IPTC among them) as offsets from the start of
  the file; when the file grows or shrinks, they are corrected so it still points at them, as ExifTool reads it.
- **Removing GPS:** the EXIF GPS directory goes, and every XMP property or structure field named `GPS…`, at any depth
  (`exif:GPSLatitude`, the IPTC Extension's location fields), a JPEG's extended packet included, which is then written
  again under the GUID its new bytes give. Every other tag stays. An XMP packet, or extension, that is not XML is
  refused rather than left, since a position in it could not be ruled out: `Strip` removes it whole.
- **Selective strip:** `KeptMetadata` names what stays (orientation, copyright and artist, colour profile, comments,
  IPTC); XMP, the camera's tags and every other application segment go. What the image needs to decode and show right
  always stays. `ImageConverter.StripExif` is this strip with `MetadataStripper.StripExifKeeps`.
- **Checked against ExifTool:** every fixture is written with a tag set, and every one carrying GPS without it, and
  ExifTool reads back every tag of the source, the maker's own groups included, and no GPS after the removal. The same
  for XMP: a title, headline and keywords set on every fixture carrying XMP and on two without, and positions written
  by ExifTool in EXIF, `exif:` and the IPTC location structure, and by hand in an extended packet, removed. The same
  for IPTC: a name, keywords and a caption outside Windows-1252 set on every fixture and on two without IPTC, and a
  multi-picture file with its IPTC after the index. And for WebP: EXIF and XMP edited, added to bare, alpha and animated
  files, GPS removed and the file stripped, every image chunk the source's and the image decoding to its pixels. And for
  TIFF: EXIF, XMP and IPTC edited on ExifTool's own TIFF, a two-page one and one with Exif and GPS directories, GPS
  removed and each stripped, every tag of every page the source's and every page decoding to its pixels.
- **Limits:** a block too large for a JPEG segment (65,527 bytes of TIFF, 65,504 of XMP packet) is refused with
  `InvalidMetadata`; Photoshop resources run across as many APP13 segments as they need.

An AVIF's EXIF and XMP are read from its `Exif` item and its
`application/rdf+xml` item, as ExifTool reads them; an EXIF item stored in more than one extent is not read. A HEIC
file, the same container around HEVC, is not read.

Important public entrypoints:

- `ImagePipeline`
- `ImageConverter`
- `ImageBatch`
- `ImageInfo`
- `ImageMetadata`
- `QrCode`
- `ImagingOptions`

## The managed codecs (`Pragmatic.Imaging.Codecs`)

A second package in this module holds the managed engine, which replaced the native library piece by
piece (#821, #991): JPEG decode (baseline, progressive, scaled 1/2 to 1/8) and encode (optimised or standard
Huffman tables), PNG decode and encode (every colour type, 1–16 bits, Adam7), WebP decode (lossless
VP8L, lossy VP8 with its alpha plane, the extended container and an animation's first frame, to the
pixels libwebp reads), lossless encode (VP8L, a colour table for 256 colours or fewer) and lossy encode
(VP8 with segments, rate-distortion mode choice and the alpha plane lossless beside it), resampling
with five
filters, and the QR, Code 128, Code 39 and EAN symbologies as matrices and bar widths. It is managed
code only, with AVX2 paths where they pay.

It also holds the rasterizer (`VectorPath`, `ImageDrawing`), which the PDF engine will draw its pages with, the pixel operations (`PixelGeometry`, `PixelAdjustments`, `GaussianBlur`) and the
EXIF tools (`ExifOrientation`, `ExifReader`, `ExifEditor`, `MetadataWriter`, `MetadataStripper`), which the PDF engine needs for the images it embeds
as much as imaging does. The font parsers the PDF spike wrote (TrueType and OpenType with CFF outlines, GPOS kerning, subsetting,
the machine's font folders) live here too, internal for now, with the glyph outlines (TrueType and CFF) text is drawn from, and
Noto Sans Regular and Bold embedded as the default font (SIL Open Font License, in `THIRD-PARTY-NOTICES.md`).

It is the **low-level layer** under `Pragmatic.Imaging` and `Pragmatic.Documents.Pdf`: its types are
public because two packages use it, and an application normally reaches it through those.
`Pragmatic.Imaging` runs on it for PNG, JPEG, WebP and every operation.

**Native AOT.** The package ships a `buildTransitive` targets file that sets
`IlcInstructionSet=x86-64-v3` (AVX2, FMA, BMI: every x64 processor since 2013) when `PublishAot` is on
and the consumer has not chosen an instruction set. Without it, ILC compiles for x86-64-v2, every AVX2
path drops out at compile time and `Vector<T>` is 128 bits wide: the spike measured the same upload
path at 32.6 ms on v2 and 27.4 ms on v3 (one run each, 2026-10-17). To target older processors, set
`IlcInstructionSet` in your project: the package keeps your choice.

### JPEG 2000 memory against OpenJPEG

One decode of `Jpeg2000DecodeBenchmarks`' files, the workload's 2448 × 1632 photograph coded by OpenJPEG, measured on
2027-01-01 with `jpeg2000-memory` (`benchmarks/Pragmatic.Imaging.Comparison.Benchmarks/Memory/Jpeg2000Memory.cs`, run in
the image of `Memory/CountingAllocator/Dockerfile`; the command is at the top of that file). BenchmarkDotNet's
*Allocated* sees the managed heap only, and gave OpenJPEG 3.25 KB; here every decoder is counted the same way:

| File | Decoder | Allocated | Held at most |
|---|---|---:|---:|
| Lossy, quality 50 | Managed | 49.6 MB | 49.6 MB |
| | OpenJPEG 2.5.4 alone | 53.2 MB | 51.7 MB |
| | OpenJPEG through Magick.NET 15.1.1 | 65.5 MB | 62.7 MB |
| Lossless | Managed | 49.8 MB | 49.8 MB |
| | OpenJPEG 2.5.4 alone | 54.1 MB | 52.6 MB |
| | OpenJPEG through Magick.NET 15.1.1 | 66.4 MB | 63.6 MB |

- **Native memory is exact.** An allocator preloaded into the process counts every block the decoding thread asks
  for, with its size, and which of them are still held, so the most held at once is not a sample. It counts OpenJPEG's
  blocks, ImageMagick's, and the managed decoder's planes, which are native. The managed decoder allocates three
  blocks, the three 16 MB component planes; OpenJPEG about 9,400 to 10,500.
- **The managed heap is an upper bound.** Its bytes (1.6 MB lossy, 1.8 MB lossless: the tile, precinct and code-block
  layout and the packet headers) are counted as held from the start of the decode to its end. Even so the managed
  decoder holds 4 to 5% less than OpenJPEG alone, and 21 to 22% less than OpenJPEG through Magick.NET, whose pixel
  cache is the difference.
- Each figure is the same in three decodes, after three decodes of warm-up, on one thread, with no garbage
  collection inside the measure and nothing native left held after the image is disposed.

## Operational notes

- **Pixel buffer lifecycle.** An `ImagePipeline` owns its pixels in native memory. Dispose it
  explicitly (`using var pipeline = ...` or `await using`): disposal gives the memory back to the
  pool at once, where a forgotten pipeline waits for its finalizer. A pipeline is not thread-safe:
  do not use one from several threads. The static helpers (`ImageConverter`, `ImageBatch`) create
  and dispose their own pipelines.
- **EXIF orientation.** `ImagePipeline.Load` and `ImageInfo.FromBytes` apply a JPEG's or PNG's
  orientation tag: the image is the size and way up it is shown. Do not rotate by the tag yourself.
- **`StripExif`** removes EXIF, XMP and the other application segments from a JPEG or PNG by copying the
  file without them: no decode, no quality loss. The orientation is kept, alone in a new EXIF block, and so
  are the colour profile, comments and IPTC. Other formats are re-encoded.

## Status

**Preview** within 1.0.0-alpha: PNG, JPEG, WebP, AVIF, BMP, GIF, TIFF, ICO, TGA, PNM, QOI, JPEG 2000 and SVG, every operation and QR codes run on
the managed engine, and the package ships no native library. See the [roadmap](https://github.com/pragmatic-design/Pragmatic.Design/blob/main/docs/ROADMAP.md).

## Documentation

- [Concepts](/modules/imaging/concepts/): architecture, pipeline model, safety limits, thread safety
- [Getting Started](/modules/imaging/getting-started/): five concrete scenarios
- [Operations Reference](/modules/imaging/operations/): full catalogue of transforms and filters
- [Deployment](/modules/imaging/deployment/): publishing, AOT and containers
- [Common Mistakes](/modules/imaging/common-mistakes/)
- [Troubleshooting](/modules/imaging/troubleshooting/)

Samples:

- [Pragmatic.Imaging.Samples](https://github.com/pragmatic-design/Pragmatic.Design/blob/main/Pragmatic.Imaging/samples/Pragmatic.Imaging.Samples/README.md)

## Requirements

- .NET 10.0+
- Every format above, the operations and QR codes run anywhere .NET does.

## License

Part of the [Pragmatic.Design](/modules/imaging/overview/) ecosystem. See [Licensing](https://github.com/pragmatic-design/Pragmatic.Design/blob/main/docs/LICENSING.md).
Pragmatic.Imaging is licensed under the **PolyForm Small Business 1.0.0** license (free for small businesses; commercial license above the threshold).
