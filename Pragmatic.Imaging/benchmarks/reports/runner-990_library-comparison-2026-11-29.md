# Imaging libraries compared, 2026-11-29

Pragmatic.Imaging against SkiaSharp, Magick.NET and NetVips on the stages of `UploadPathBenchmarks` (#990), all in one
run of `.github/workflows/imaging-comparison.yml` on the CI runner:

- run: https://github.com/pragmatic-design/Pragmatic.Design/actions/runs/46237057721
- commit: `907815a8a9417488a558f0abd063e7ba7d10bf80` (main, after #1046)
- runner: GitHub's `ubuntu-latest`, the machine BenchmarkDotNet names below

A report of one day on one runner, never a baseline. Every number below is copied from the run's artifact.

## Versions and licences

The versions are those the run reports (the table under "Sizes and quality"). Each licence is the expression the
package declares on nuget.org, read on 2026-11-28; Pragmatic.Imaging's is in `docs/LICENSING.md`. The comparison
packages are referenced by the benchmark project only, and `scripts/comparison-libraries.mjs` fails the gate if a shipped
package depends on one.

| Library | Package and version | Licence |
|---|---|---|
| Pragmatic.Imaging | this commit | PolyForm Small Business, commercial per project above its threshold |
| SkiaSharp | SkiaSharp 4.153.1 (+ NativeAssets.Linux.NoDependencies) | MIT |
| Magick.NET | Magick.NET-Q8-AnyCPU 15.1.1, ImageMagick 7.1.2-36 Q8 | Apache-2.0 |
| NetVips | NetVips 3.2.0 | MIT |
| libvips | NetVips.Native.linux-x64 8.18.8 | LGPL-3.0-or-later: run by the benchmark, never redistributed |

## How each library is driven

Every library runs on one thread, and each takes its own fastest path:

- **Pragmatic.Imaging**: `ManagedPipeline`, the code the regular benchmarks time. The thumbnail is a scaled JPEG decode, then
  Lanczos-3.
- **SkiaSharp** (JPEG through libjpeg-turbo): a scaled `SKCodec` decode, then Mitchell's cubic. Skia has no Lanczos filter,
  so its resizes do less work than the others'.
- **Magick.NET** (ImageMagick 7, Q8): the `jpeg:size` hint, which lets libjpeg shrink on load, then Lanczos.
  `ResourceLimits.Thread = 1`.
- **NetVips** (libvips, JPEG through libjpeg-turbo): `thumbnail_buffer` (shrink-on-load and Lanczos-3), `Concurrency = 1`.
  The operation cache is off, and every stage ends in a copy to memory or an encode, since libvips is lazy.

Before anything was timed, every stage of every library ran once and its output was checked:

- the sizes the stage names;
- a PNG round trip identical to the source, pixel for pixel;
- JPEGs that SkiaSharp reads back at the right size.

ImageSharp is not compared. 3.2 and later fail the build without a Six Labors licence key, and 3.1.12, the last release
without that check, carries six security advisories fixed only from 3.2 (owner's decision, 2026-11-28).

## Sizes and quality

File sizes in bytes. The SSIM is the small encode's luma against its source, which is the same for every library.

| Library | Version | Pipeline JPEG (B) | PNG zlib 1 (B) | PNG default (B) | Small JPEG q85 (B) | Small JPEG SSIM (luma) |
|---|---|---|---|---|---|---|
| Pragmatic.Imaging | 1.0.0-alpha.0 | 12,650 | 2,882,951 | 1,606,894 | 10,288 | 0.9345 |
| SkiaSharp | 4.153.1 | 12,611 | 1,917,116 | 1,611,711 | 10,475 | 0.9346 |
| Magick.NET | 15.1.1 (ImageMagick 7.1.2-36 Q8) | 13,064 | 2,019,323 | 1,698,634 | 10,492 | 0.9341 |
| NetVips | 3.2.0.0 (libvips 8.18.8) | 14,131 | 4,596,793 | 3,619,833 | 12,335 | 0.9346 |

## Timings

```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.17GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host]     : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v3
  DefaultJob : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v3


```
| Method     | Categories                             | Library           | Mean         | Error       | StdDev      | Gen0      | Gen1      | Gen2      | Allocated  |
|----------- |--------------------------------------- |------------------ |-------------:|------------:|------------:|----------:|----------:|----------:|-----------:|
| Decode     | 1 Decode JPEG 4MP                      | Magick.NET        |  34,136.9 μs |   155.65 μs |   137.98 μs |         - |         - |         - |     3328 B |
| Decode     | 1 Decode JPEG 4MP                      | NetVips           |  17,695.6 μs |   202.62 μs |   189.53 μs |   31.2500 |   31.2500 |   31.2500 |     1769 B |
| Decode     | 1 Decode JPEG 4MP                      | Pragmatic.Imaging |  11,366.7 μs |    68.49 μs |    53.47 μs |         - |         - |         - |     1512 B |
| Decode     | 1 Decode JPEG 4MP                      | SkiaSharp         |  28,895.5 μs |   101.22 μs |    89.73 μs |         - |         - |         - |      299 B |
|            |                                        |                   |              |             |             |           |           |           |            |
| Thumbnail  | 2 Decode+Thumbnail                     | Magick.NET        |  17,894.2 μs |    80.34 μs |    75.15 μs |         - |         - |         - |     5412 B |
| Thumbnail  | 2 Decode+Thumbnail                     | NetVips           |  12,767.7 μs |   145.86 μs |   136.43 μs |   31.2500 |   31.2500 |   31.2500 |     2110 B |
| Thumbnail  | 2 Decode+Thumbnail                     | Pragmatic.Imaging |  11,492.7 μs |    36.34 μs |    32.21 μs |         - |         - |         - |    36488 B |
| Thumbnail  | 2 Decode+Thumbnail                     | SkiaSharp         |  13,908.4 μs |    53.65 μs |    47.56 μs |         - |         - |         - |      570 B |
|            |                                        |                   |              |             |             |           |           |           |            |
| Pipeline   | 3 Decode+Thumbnail+Encode JPEG         | Magick.NET        |  18,829.6 μs |   108.71 μs |   101.69 μs |         - |         - |         - |    19596 B |
| Pipeline   | 3 Decode+Thumbnail+Encode JPEG         | NetVips           |  13,479.0 μs |    58.60 μs |    54.82 μs |   31.2500 |   31.2500 |   31.2500 |    17318 B |
| Pipeline   | 3 Decode+Thumbnail+Encode JPEG         | Pragmatic.Imaging |  12,089.9 μs |    75.95 μs |    71.04 μs |         - |         - |         - |   100576 B |
| Pipeline   | 3 Decode+Thumbnail+Encode JPEG         | SkiaSharp         |  15,390.3 μs |    22.31 μs |    18.63 μs |         - |         - |         - |    13531 B |
|            |                                        |                   |              |             |             |           |           |           |            |
| PngDefault | 4 PNG 2MP decode+encode, default level | Magick.NET        | 982,629.8 μs | 3,203.73 μs | 2,996.77 μs |         - |         - |         - |  1716248 B |
| PngDefault | 4 PNG 2MP decode+encode, default level | NetVips           | 118,497.9 μs |   835.82 μs |   781.83 μs |         - |         - |         - |  3622133 B |
| PngDefault | 4 PNG 2MP decode+encode, default level | Pragmatic.Imaging | 259,944.4 μs | 1,376.19 μs | 1,287.29 μs |         - |         - |         - |  5745800 B |
| PngDefault | 4 PNG 2MP decode+encode, default level | SkiaSharp         | 435,158.2 μs | 1,116.96 μs |   990.15 μs |         - |         - |         - |  1612456 B |
|            |                                        |                   |              |             |             |           |           |           |            |
| PngFastest | 4 PNG 2MP decode+encode, zlib 1        | Magick.NET        | 186,238.2 μs |   713.18 μs |   632.21 μs |         - |         - |         - |  2028579 B |
| PngFastest | 4 PNG 2MP decode+encode, zlib 1        | NetVips           |  68,694.7 μs |   523.78 μs |   464.32 μs |         - |         - |         - |  4599412 B |
| PngFastest | 4 PNG 2MP decode+encode, zlib 1        | Pragmatic.Imaging |  46,469.1 μs |   197.31 μs |   164.76 μs |         - |         - |         - | 11218808 B |
| PngFastest | 4 PNG 2MP decode+encode, zlib 1        | SkiaSharp         | 115,617.7 μs |   785.46 μs |   734.72 μs |         - |         - |         - |  1917781 B |
|            |                                        |                   |              |             |             |           |           |           |            |
| Resize     | 5 Thumbnail from RGBA 4MP              | Magick.NET        | 171,036.5 μs | 3,255.87 μs | 3,343.54 μs |         - |         - |         - |     1944 B |
| Resize     | 5 Thumbnail from RGBA 4MP              | NetVips           |  10,342.7 μs |   203.82 μs |   209.31 μs | 1000.0000 | 1000.0000 | 1000.0000 |    10007 B |
| Resize     | 5 Thumbnail from RGBA 4MP              | Pragmatic.Imaging |   4,305.8 μs |    49.65 μs |    46.45 μs |         - |         - |         - |    35056 B |
| Resize     | 5 Thumbnail from RGBA 4MP              | SkiaSharp         |   3,859.7 μs |     7.06 μs |     5.90 μs |         - |         - |         - |      304 B |
|            |                                        |                   |              |             |             |           |           |           |            |
| Encode     | 6 Encode JPEG 400x267 q85              | Magick.NET        |     887.4 μs |     1.75 μs |     1.46 μs |         - |         - |         - |    13285 B |
| Encode     | 6 Encode JPEG 400x267 q85              | NetVips           |   1,109.1 μs |     9.96 μs |     9.31 μs |   27.3438 |   27.3438 |   27.3438 |    13850 B |
| Encode     | 6 Encode JPEG 400x267 q85              | Pragmatic.Imaging |     384.7 μs |     0.89 μs |     0.79 μs |    2.9297 |         - |         - |    54664 B |
| Encode     | 6 Encode JPEG 400x267 q85              | SkiaSharp         |   1,530.0 μs |     8.63 μs |     8.07 μs |         - |         - |         - |    10824 B |

## Reading

- **JPEG: Pragmatic.Imaging is the fastest at every stage.** The full decode of the 4 MP photograph takes 11.4 ms, against
  17.7 for NetVips, 28.9 for SkiaSharp and 34.1 for Magick.NET. The upload pipeline (decode, thumbnail, encode) takes 12.1 ms,
  against 13.5, 15.4 and 18.8. The small encode takes 0.38 ms, against 0.89 to 1.53, and gives the smallest file, at an
  SSIM within 0.0005 of the others'.
- **PNG at zlib 1, the level the module writes: fastest, but not the smallest.** 46.5 ms against 68.7 for NetVips and
  115.6 for SkiaSharp. The file is 2.88 MB against SkiaSharp's 1.92 MB and Magick.NET's 2.02 MB; only NetVips' is larger.
- **PNG at each library's default level: NetVips is fastest, with a file more than twice as large.** NetVips takes
  118.5 ms for 3.62 MB. At the same size (1.61 MB), Pragmatic.Imaging takes 259.9 ms against SkiaSharp's 435.2 ms.
- **The resize from raw pixels: SkiaSharp is ahead,** 3.86 ms against 4.31, so Pragmatic.Imaging takes 12% longer. SkiaSharp
  runs a cubic filter where the others run Lanczos.
- **Managed allocations: Pragmatic.Imaging allocates the most in several rows,** 11.2 MB on the PNG round trip among them
  (#1045). BenchmarkDotNet counts managed memory only, and the other three keep their working memory in native code it
  does not see. The fair comparison of memory is peak memory under concurrency, which #990 still has to measure.
