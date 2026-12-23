---
title: "Operations Reference"
description: "Complete catalogue of transformations and filters on `ImagePipeline`, plus the static helpers. Pipeline transforms modify the image in place and return `this` f"
editUrl: https://github.com/pragmatic-design/Pragmatic.Design/edit/main/Pragmatic.Imaging/docs/operations.md
sidebar:
  order: 5
---
Complete catalogue of transformations and filters on `ImagePipeline`, plus the static helpers. Pipeline transforms modify the image in place and return `this` for chaining.

---

## Transformations

### `Resize(width, height, filter)`

Resize to exact dimensions. Does **not** preserve aspect ratio: if the ratio differs from the source, the image is stretched. `filter` defaults to `ResizeFilter.Lanczos3`.

```csharp
pipe.Resize(800, 600, ResizeFilter.Lanczos3);
```

`ResizeFilter` values, in order of quality/cost:

| Filter | When to use |
|--------|-------------|
| `Nearest` | Pixel art, speed-critical paths; fastest |
| `Triangle` | Linear; quick downscale, acceptable quality |
| `CatmullRom` | Cubic; good general-purpose, moderate cost |
| `Gaussian` | Soft result, useful for thumbnails |
| `Lanczos3` | Highest-quality (default), slowest |

Passing `0` for either dimension throws `ArgumentException`.

An image with any translucent pixel is resampled with **premultiplied alpha** (colour times alpha, divided back after), so a transparent neighbour does not darken an edge: the dark fringe around a resized transparent PNG does not appear. An opaque image takes the straight path, where premultiplying would change nothing, and gives the native library's result. The same holds for `Thumbnail`.

### `Thumbnail(maxWidth, maxHeight, filter, allowUpscale)`

Fit the image inside the bounding box while **preserving aspect ratio**. At most one dimension hits the bound; the other is smaller. By default it never upscales: a source already smaller than the box is returned at its original size. Pass `allowUpscale: true` to enlarge small sources up to the box.

```csharp
pipe.Thumbnail(400, 400);                              // 800×600 → 400×300
pipe.Thumbnail(400, 400, ResizeFilter.CatmullRom);     // faster than Lanczos3
pipe.Thumbnail(400, 400, allowUpscale: true);          // 200×150 → 400×300
```

### `ImagePipeline.LoadThumbnail(data, maxWidth, maxHeight, filter, allowUpscale, options)`

`Load` followed by `Thumbnail`, when the thumbnail is all you need from the file. A JPEG is decoded at the largest reduction its DCT allows (a half, a quarter or an eighth) that still covers the thumbnail, and only the rest is resized, so the whole image never exists in memory. On a 4 MP photograph into 400 × 300 it takes 5.8 ms against 9.7 ms for `Load(...).Thumbnail(...)` (2026-12-01, Ryzen 9 9950X).

```csharp
using var thumb = ImagePipeline.LoadThumbnail(upload, 400, 300);
var jpeg = thumb.Encode(ImageFormat.Jpeg, 85);
```

The decoder hands its rows straight to the resize, through the sRGB conversion when the file's profile asks for one, so the decoded image is never held as pixels: the only pixel buffer the load allocates is the thumbnail's. A baseline JPEG is also decoded one row of its coding blocks (8 or 16 pixels tall) at a time, so the memory a load holds does not grow with the image's height; a progressive JPEG keeps its whole decoded components until its last scan. A JPEG with a grey or table-based profile to convert, or a resize with `ResizeFilter.Nearest`, takes the whole-image path. The resize works on the image as stored and the EXIF orientation is applied to the thumbnail, so a rotated photo's pixels differ slightly from `Load(...).Thumbnail(...)`'s, which rotates first.

The size is the one `Thumbnail` gives, exactly, and the limits in `ImagingOptions` apply to the whole image, as `Load` applies them. The pixels are not the full decode's: the DCT's reduction averages blocks where Lanczos weighs neighbours. On the reference photographs the two agree within SSIM 0.99 and 64 levels on any sample, at edges. Other formats are decoded whole and resized, with the same pixels as `Load(...).Thumbnail(...)`. `ImageConverter.Thumbnail` takes this path.

`ImageConverter.Thumbnail(upload, 400, 300, ImageFormat.Jpeg)` goes one step further for a JPEG written as a JPEG: the resize hands its rows to the encoder, which turns sixteen of them at a time into coding blocks, so not even the thumbnail is held as pixels. The file is the one `LoadThumbnail(...).Encode(ImageFormat.Jpeg, quality)` writes, byte for byte. A photo with an EXIF orientation to apply goes through `LoadThumbnail`, since turning it needs the whole thumbnail.

### `Crop(x, y, width, height)`

Cut a rectangular region. Coordinates are pixels from the top-left corner.

```csharp
pipe.Crop(x: 100, y: 100, width: 400, height: 300);
```

A zero dimension, or a region extending past the image bounds, throws `ArgumentException`.

### `Rotate(degrees)`

Rotate by 90, 180, or 270 degrees (positive = clockwise). Arbitrary angles are **not supported**: only the lossless quarter turns, which move pixels without resampling them.

```csharp
pipe.Rotate(90);    // landscape → portrait
pipe.Rotate(270);   // equivalent to Rotate(-90)
```

Any other value throws `ArgumentException`.

### `FlipHorizontal()` / `FlipVertical()`

Mirror the image along the corresponding axis.

```csharp
pipe.FlipHorizontal();   // left-right mirror
pipe.FlipVertical();     // top-bottom mirror
```

---

## Filters

### `Grayscale()`

Convert to luminance (ITU-R BT.601). The pixel format stays what it was (pixels just have R=G=B; a grey image is left as it is); the alpha channel is preserved.

```csharp
pipe.Grayscale();
```

### `Blur(sigma)`

Gaussian blur. `sigma` is the standard deviation in pixels; `1.0` is light, `5.0` is heavy. `0` means the default of `0.8`; a negative, NaN or infinite sigma throws `ArgumentOutOfRangeException`. Edges are extended by repeating the border pixels, and alpha is blurred like a colour. An image with any translucent pixel is blurred with **premultiplied alpha**, so the colour of a pixel nobody sees (the black, or white, under a transparent area) does not leak into its visible neighbours; an opaque image gives the native library's result.

```csharp
pipe.Blur(sigma: 2.0f);
```

### `Sharpen(sigma, threshold)`

Unsharp-mask sharpening: `amount` times the difference from a blur is added back. `sigma` (default `1.0`, must be positive) controls the underlying blur radius; `threshold` (default `1`) is the minimum channel difference that triggers sharpening; `amount` (default `1.0`, zero or more) is the strength. Every channel is sharpened, alpha included. On an image with translucent pixels the difference is taken premultiplied, as for `Blur`, so a hidden colour is not subtracted from a visible edge.

```csharp
pipe.Sharpen();                                       // sigma 1.0, threshold 1, amount 1
pipe.Sharpen(sigma: 1.5f, threshold: 3);              // wider, ignores micro-noise
pipe.Sharpen(sigma: 1.5f, threshold: 2, amount: 1.5f); // stronger
```

### `Convolve(kernel, kernelWidth, bias)`

Any convolution kernel: `kernel` holds the weights row by row, `kernelWidth` wide, both sides odd. Each weight multiplies the pixel it lies over (the kernel is not flipped, as SciPy's `correlate`), and `bias` is added as a fraction of full scale (`0.5` is mid-grey). Colour is convolved; alpha is kept, so a kernel whose weights sum to zero does not make the image transparent. Edges repeat the border pixels.

```csharp
pipe.Convolve([-2, -1, 0, -1, 1, 1, 0, 1, 2], kernelWidth: 3);           // emboss
pipe.Convolve([-1, 0, 1, -2, 0, 2, -1, 0, 1], kernelWidth: 3, bias: 0.5f); // vertical edges on grey
```

### `Median(radius)`

Each channel, alpha included, replaced by the median of the square of `radius` (default `1`, a 3 × 3 window) around it: removes salt-and-pepper noise and keeps edges. 8-bit images slide a histogram, so the cost grows with the radius, not its square.

### `Sobel()`

Edge detection: the gradient magnitude of the luma, written in grey, alpha kept. The scale is scikit-image's (each kernel over four, magnitude `√((h² + v²) / 2)`), so a hard black-to-white edge reads about 70% of white.

### `Brightness(value)`

Add a constant to red, green and blue. Range `-255` to `+255`; each channel is clamped to 0–255, and alpha is unchanged.

```csharp
pipe.Brightness(20);       // brighten
pipe.Brightness(-30);      // darken
```

### `Contrast(value)`

Contrast adjustment: each channel's distance from mid-grey is scaled by `((100 + value) / 100)²`. `0` is identity; positive values increase contrast, negative flatten. Typical range `-100` to `+100`. Alpha is scaled too, as the native library did.

```csharp
pipe.Contrast(20f);        // more contrast
pipe.Contrast(-15f);       // flatter
```

---

## Colour and tone

Each works in place on the colour channels and keeps alpha.

| Operation | What it does |
|---|---|
| `Saturate(amount)` | `0` greyscale, `1` unchanged, above `1` more vivid (CSS `saturate()`) |
| `HueRotate(degrees)` | rotates every hue, keeping luma (CSS `hue-rotate()`) |
| `Sepia(amount)` | `0` unchanged to `1` full sepia (CSS `sepia()`) |
| `Invert()` | inverts the colours (CSS `invert(1)`) |
| `Tint(red, green, blue, amount)` | luma times the colour, mixed with the pixel by `amount` |
| `Gamma(gamma)` | `v^(1/gamma)`; above `1` brightens the mid-tones |
| `Levels(inputBlack, inputWhite, gamma, outputBlack, outputWhite)` | stretches the input range to the output range, through a gamma |
| `Curves(points)` | a monotone tone curve through (input, output) points |
| `Threshold(level)` | white where the Rec. 709 luma reaches `level`, black elsewhere |

---

## Geometry

| Operation | What it does |
|---|---|
| `Rotate(degrees, background, expand)` | clockwise by any angle, bilinear; `expand` grows the canvas to hold the whole image |
| `Affine(matrix, width, height, background)` | the forward map, six numbers, onto a canvas |
| `Perspective(corners, background)` | moves the corners (top-left, top-right, bottom-right, bottom-left) to four points |
| `Pad(left, top, right, bottom, colour)` | extends the canvas |
| `Trim(tolerance)` | cuts the border of the top-left pixel's colour, within `tolerance` steps on every channel |
| `SmartCrop(width, height, strategy)` | crops to the size, keeping what matters, as libvips's smartcrop decides it |
| `SmartCrop(aspectRatio, strategy)` | the same, to the largest area of that aspect ratio the image holds |

`SmartCropStrategy.Attention` (the default) centres the crop on what draws the eye: edges, skin tones and saturated colour,
scored on a 32-pixel copy. `SmartCropStrategy.Entropy` trims the duller edge, a slice at a time. Entropy picks the rectangle
libvips picks on the reference photographs. Attention finds its point on a copy reduced by another resampler, and on nine of
twelve reference crops lands on libvips's own cell. Where libvips's map has two peaks of almost one height, it lands on the
other, which libvips itself rates within 4% of its best. `SmartCrop.AttentionCentre` returns that point, the image's focal
point, without cropping.

The transforms sample premultiplied, so a transparent background does not darken the edge it meets. `Rgba` names a
colour: `Rgba.Transparent`, `Rgba.White`, `Rgba.Black`, or `new Rgba(r, g, b, a)`.

---

## Composition

Each takes another pipeline, whose current image it reads and leaves unchanged.

| Operation | What it does |
|---|---|
| `Composite(overlay, x, y, opacity, mode)` | draws the overlay with its top-left corner at (x, y), which may lie outside; what falls off is dropped |
| `Mask(mask)` | multiplies each pixel's alpha by the mask's Rec. 709 luma times its alpha; the two must be the same size |
| `Watermark(mark, position, margin, opacity)` | draws the mark anchored `margin` pixels in from a corner, a side or the centre, or tiled |

```csharp
using var logo = ImagePipeline.Load(logoBytes);
using var shadow = ImagePipeline.Load(shadowBytes);

pipe.Composite(shadow, x: 40, y: 40, opacity: 0.6f, mode: BlendMode.Multiply)
    .Watermark(logo, WatermarkPosition.BottomRight, margin: 16, opacity: 0.5f);
```

`BlendMode` is one of `Normal`, `Multiply`, `Screen`, `Overlay`, `Darken` and `Lighten`: the separable modes of the W3C
Compositing and Blending specification, then source-over. The overlay's alpha times `opacity` says how much of the
blend shows. The result is checked against Skia: within two 8-bit steps over an opaque image, three over a translucent
one, half a step on average.

`WatermarkPosition` names a corner, a side, `Center`, or `Tiled`. `Tiled` repeats the mark from the top-left corner, with
the margin before the first copy and between each. A mark is drawn in normal mode.

The pixels are taken as they are: an overlay loaded with a different colour profile from the image is not converted.
`Mask` needs an image with alpha.

---

## Analysis

Each reads the current image and changes nothing.

| Operation | What it returns |
|---|---|
| `Histogram()` | an `ImageHistogram`: 256 counts each of red, green, blue, alpha and luma (ITU-R 601-2, as Pillow's `L`) |
| `DominantColours(count)` | at most `count` colours (default 5), each with the share of the visible pixels nearest to it, the largest first |
| `PerceptualHash()` | a 64-bit pHash, as the ImageHash package computes it |
| `DifferenceHash()` | a 64-bit dHash, as ImageHash computes it: cheaper, less robust to retouching |
| `BlurHash(componentsX, componentsY)` | a BlurHash string (default 4 × 3 components), for a blurred placeholder |
| `ThumbHash()` | a ThumbHash, about 25 bytes that keep the colours, the aspect ratio and the transparency |

`ImagePipeline.FromBlurHash(hash, width, height)` and `ImagePipeline.FromThumbHash(hash)` decode a placeholder back into a pipeline, to encode as PNG or WebP for a page that cannot decode the hash itself.

```csharp
var placeholder = pipe.ThumbHash();                    // store it beside the image
using var preview = ImagePipeline.FromThumbHash(placeholder);
byte[] png = preview.Encode();                         // 32 pixels on the long side
```

Both hashes are computed on a copy made to fit 100 × 100, the most ThumbHash takes and more than a placeholder needs. The strings and bytes are the reference implementations', on the test images their repositories publish. One difference is deliberate: BlurHash's maximum AC value is the largest magnitude, as the specification's reference encoder (Swift) and the C one take it, where the TypeScript encoder on npm takes the largest signed value and writes another string for some images. Every BlurHash decoder reads either.

```csharp
var hash = pipe.PerceptualHash();
var isNearDuplicate = PerceptualHash.Distance(hash, stored) <= 16;
```

`PerceptualHash.Distance` counts the bits that differ. On the reference photographs, a copy resized, recompressed as JPEG at quality 50, brightened, given more contrast or cropped by 3% a side is within 12 bits, and a different photograph at least 30 away; 16 sits between the two.

The dominant colours come from the quantizer the GIF and PNG8 encoders use, Wu's, over the pixels whose alpha is not zero.

---

## Encoding

### `Encode(format, quality)` / `EncodeTo(stream, format, quality)`

`Encode` returns the encoded `byte[]`; `EncodeTo` writes to a stream. `format` defaults to `ImageFormat.Png`, `quality` (a `byte`, 1–100) defaults to `90`.

```csharp
byte[] png  = pipe.Encode();                                // PNG
byte[] jpeg = pipe.Encode(ImageFormat.Jpeg, quality: 85);
pipe.EncodeTo(output, ImageFormat.WebP);
```

`quality` applies to **JPEG, WebP and AVIF**; WebP is written lossy at it, and lossless/paletted formats ignore it. Supported output formats: PNG, JPEG, WebP, AVIF, GIF (first frame), BMP, TIFF.

### `EncodeWebP(encoding, quality, level)` / `EncodeWebPTo(stream, encoding, quality, level)`

WebP, lossless or lossy by name. `WebPEncoding.Lossless` writes a VP8L file every pixel of which decodes back exactly; `WebPEncoding.Lossy`, what `Encode(ImageFormat.WebP, quality)` writes, a VP8 frame at `quality`, 0 to 100 on libwebp's scale (default 75), with an image's alpha kept exactly in an `ALPH` chunk beside it.

`level` chooses between two lossless encoders, and lossy ignores it. Every level but `CompressionLevel.SmallestSize` writes the fast one, image-webp's shape: about 14 ms for the benchmarks' 2 MP image, files 3% to 11% larger than libwebp's. `SmallestSize` predicts each 16 × 16 block with its own mode and adds a colour cache: 0.95 to 0.98 of libwebp's file at its default effort, in some 230 ms against libwebp's 370.

```csharp
byte[] webp = pipe.EncodeWebP(WebPEncoding.Lossy, quality: 80);
pipe.EncodeWebPTo(output, WebPEncoding.Lossy);
byte[] smallest = pipe.EncodeWebP(WebPEncoding.Lossless, level: CompressionLevel.SmallestSize);
```

The lossy file matches libwebp's at the effort SkiaSharp runs it (method 3): on the reference photographs, SSIM within 0.001 at 50, 75 and 90 and files within 0.2% of its size. `ImageConverter` and `ImageBatch` take an `ImageFormat`, and so write WebP lossy at their quality; for lossless, encode from a pipeline.

### `EncodePng8(dither)` / `EncodePng8To(stream, dither)`

An indexed PNG of at most 256 colours, at 1, 2, 4 or 8 bits a pixel, the fewest its palette needs. An image of at most 256 colours, alpha counted, is written without loss, each colour with its own alpha. A photograph is quantized as the GIF encoder quantizes it (Wu's palette refined by Lloyd's iterations), and there alpha is none or full: a translucent pixel is drawn opaque. `dither: true` diffuses the error (Floyd-Steinberg), which hides banding in gradients.

```csharp
byte[] icon = pipe.EncodePng8();
pipe.EncodePng8To(output, dither: true);
```

A profile kept with `ColorProfileHandling.Keep` is embedded, as in a full-colour PNG.

Encoding **does not** dispose the pipeline: encode multiple times or keep transforming. The async variants `EncodeAsync` / `EncodeToStreamAsync` offload to the thread pool.

---

## Inspection

### `ImageInfo.FromBytes(bytes)` / `FromStream(stream, maxBytes)` / `FromStreamAsync(...)`

Parse the header to read dimensions and format without a full decode.

```csharp
public readonly record struct ImageInfo(uint Width, uint Height, ImageFormat Format);
```

`FromStream` reads at most `maxBytes` (default 64 KB), enough for any header, and does **not** drain the stream. Use it to validate uploads before committing to a full `ImagePipeline.Load`; rewind the stream (`stream.Position = 0`) before loading.

---

## QR codes

### `QrCode.GeneratePng(text, moduleSize, margin, errorCorrection)` / `GeneratePng(text, output, moduleSize, margin, errorCorrection)`

Generate a PNG-encoded QR code as `byte[]`, or write it to a stream. `GeneratePngAsync` offloads to the thread pool.

| Parameter | Default | Meaning |
|-----------|---------|---------|
| `text` | n/a | Payload: URL, text, any UTF-8 string (non-empty) |
| `moduleSize` | `10` | Pixels per QR module (1–1000) |
| `margin` | `2` | Quiet-zone size in modules (≤100) |
| `errorCorrection` | `QrErrorCorrection.M` | How much of the symbol may be lost and still be read: `L` about 7%, `M` 15%, `Q` 25%, `H` 30% |

```csharp
byte[] qr = QrCode.GeneratePng("https://pragmaticdesign.net");
QrCode.GeneratePng("payload", output: fileStream, moduleSize: 8, margin: 2);
byte[] printed = QrCode.GeneratePng("INV-2026-0001", errorCorrection: QrErrorCorrection.H); // survives a smudge
```

The text is encoded as UTF-8, split into numeric, alphanumeric (`0-9`, `A-Z`, space and `$%*+-./:`) and byte segments in the fewest bits, in the smallest version that holds it. Digits take about 3.3 bits each, upper-case letters 5.5, any other byte 8, so an invoice number or a run of digits inside a URL makes a smaller symbol than its bytes would. At version 40 a symbol holds:

| Level | Digits | Alphanumeric | Bytes |
|-------|--------|--------------|-------|
| L | 7,089 | 4,296 | 2,953 |
| M | 5,596 | 3,391 | 2,331 |
| Q | 3,993 | 2,420 | 1,663 |
| H | 3,057 | 1,852 | 1,273 |

Longer text throws `ArgumentException`; so does an image side over 8,192 pixels (`ImagingException`). Output is always PNG, black on white: no colour or logo. Kanji mode is not used. For richer QR output, use a dedicated library.

---

## Combining operations

```csharp
// Thumbnail for a gallery
pipe.Thumbnail(400, 400, ResizeFilter.CatmullRom);
var webp = pipe.Encode(ImageFormat.WebP);

// Sharpened grayscale scan
pipe.Resize(2048, 2048)
    .Grayscale()
    .Sharpen(sigma: 1.5f, threshold: 2);
var png = pipe.Encode(ImageFormat.Png);

// Rotate + crop + re-encode
pipe.Rotate(90)
    .Crop(x: 100, y: 200, width: 600, height: 400);
var jpeg = pipe.Encode(ImageFormat.Jpeg, quality: 90);
```

Operations apply in order. Ordering matters: `Crop → Resize` keeps the crop, then scales; `Resize → Crop` crops the resized image.

---

## One-liner helpers: `ImageConverter`

Static wrappers that open a pipeline, do one operation, encode, and return `byte[]`. Each has a sync and an `…Async` (thread-pool-offloaded, cancellable) form.

```csharp
byte[] thumb = ImageConverter.Thumbnail(bytes, maxWidth: 400, maxHeight: 400, format: ImageFormat.Jpeg, quality: 90);
byte[] webp  = ImageConverter.Convert(bytes, ImageFormat.WebP);
byte[] fixed = ImageConverter.Resize(bytes, 1024, 768);
byte[] clean = ImageConverter.StripExif(bytes);   // drop EXIF and XMP, keep the pixels

byte[] thumb2 = await ImageConverter.ThumbnailAsync(bytes, 400, 400, ct: ct);
```

`StripExif(image, quality = 95, options)` removes EXIF and XMP. A JPEG or PNG is not decoded: it is `ImageMetadata.Strip` with `MetadataStripper.StripExifKeeps`, so a JPEG keeps its exact compressed data. The orientation tag is kept, alone in a new EXIF block, so the photo still shows upright; camera, GPS and timestamps go, and so do a PNG's tIME and a JPEG's application segments other than JFIF, Adobe, the colour profile and IPTC, while colour profiles, comments, IPTC and PNG text chunks stay. To keep a different set (the copyright, say), call `ImageMetadata.Strip` with your own `KeptMetadata`. Other formats are decoded and re-encoded in the same format, and `quality` applies only there. Every method takes an optional `ImagingOptions`.

---

## Batch processing: `ImageBatch`

`ImageBatch` is **static**; there is no instance to construct. Inputs are `IReadOnlyList<byte[]>`.

```csharp
byte[][] thumbs    = await ImageBatch.ThumbnailsAsync(images, 256, 256, ImageFormat.WebP, maxConcurrency: 4);
byte[][] converted = await ImageBatch.ConvertAsync(images, ImageFormat.WebP, quality: 80, maxConcurrency: 4);

byte[][] custom = await ImageBatch.ProcessAsync(images, data =>
{
    using var pipe = ImagePipeline.Load(data.Span);
    pipe.Grayscale().Thumbnail(200, 200);
    return pipe.Encode(ImageFormat.Png);
}, maxConcurrency: 4);
```

`maxConcurrency: 0` defaults to `Environment.ProcessorCount / 2`. A `SemaphoreSlim` caps how many pipelines are alive at once, so you don't exhaust the native memory their pixels live in.

**Failure semantics.** Each item runs independently. A failed item is wrapped in `ImageBatchItemException`, which carries the input `Index`. Because the result is awaited via `Task.WhenAll`, awaiting the batch **re-throws the first** failed item's `ImageBatchItemException`. If you need every failure, don't rely on the throw: process items in smaller batches, or wrap your per-item operation to capture its own result/error.

---

## What's not supported

- Colour-space conversion (sRGB assumed throughout)
- EXIF-preserving operations (an encode writes no EXIF; the orientation is applied to the pixels on load, so nothing is lost by it)
- AVIF of 10 or 12 bits, with film grain, or animated ([concepts](/modules/imaging/concepts/#avif))
- Floating-point / HDR pixel formats

For any of the above, use ImageSharp or a dedicated tool.

---

## Related

- [concepts.md](/modules/imaging/concepts/): pipeline lifecycle, thread safety, error model
- [native-deployment.md](/modules/imaging/native-deployment/): deploying the native binary
