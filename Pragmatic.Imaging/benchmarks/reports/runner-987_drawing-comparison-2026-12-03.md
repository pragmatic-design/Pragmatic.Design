# Drawing compared with SkiaSharp, 2026-12-03

Pragmatic.Imaging's rasterizer against SkiaSharp's on the six drawing scenes of #987, in one run of
`.github/workflows/imaging-comparison.yml` on the CI runner:

- run: https://github.com/pragmatic-design/Pragmatic.Design/actions/runs/47190698648
- commit: `754518f7b1848bba9e64e5700354a98a8681a7cf` (`feat/imaging-raster-bench`)
- runner: GitHub's `ubuntu-latest`, an AMD EPYC 9V74 (the machine BenchmarkDotNet names below)

A report of one day on one runner, never a baseline. Every number below is copied from the run's artifact. The same run
timed the upload stages of #990 again; those are reported in `runner-990_library-comparison-2026-11-29.md` and are not
repeated here.

## How each library is driven

- **Pragmatic.Imaging**: `ImageDrawing` on a `PixelBuffer`. The paints and the clip mask are made once and kept, as an
  application drawing the same scene again would keep them; the clip is drawn again on every draw with
  `ClipMask.Reset` and `Intersect`.
- **SkiaSharp** 4.153.1: an `SKCanvas` on an RGBA bitmap, anti-aliased, with its `SKPaint` objects made once; the clip
  is set again on every draw with `ClipPath`.

Both draw on one thread and start each draw from a white canvas. Before anything was timed, each scene was drawn by both
and the pictures compared; the run refuses to time a scene below an SSIM of 0.98 or above a mean difference of 1.5 steps.

| Scene | SSIM (luma) against SkiaSharp | Mean difference (steps of 255) |
|---|---|---|
| Shapes | 0.9997 | 0.05 |
| Strokes | 0.9997 | 0.13 |
| Dashes | 0.9984 | 0.19 |
| Clip | 0.9998 | 0.03 |
| Gradients | 0.9996 | 0.03 |
| Text | 0.9967 | 0.75 |

## Timings

```

BenchmarkDotNet v0.15.8, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 9V74 2.87GHz, 1 CPU, 4 logical and 2 physical cores
.NET SDK 11.0.100
  [Host]     : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v3
  DefaultJob : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v3


```
| Method | Scene     | Library           | Mean        | Error    | StdDev   | Allocated |
|------- |---------- |------------------ |------------:|---------:|---------:|----------:|
| Draw   | Shapes    | Pragmatic.Imaging |   214.75 μs | 2.835 μs | 2.651 μs |         - |
| Draw   | Shapes    | SkiaSharp         |   596.08 μs | 0.680 μs | 0.567 μs |         - |
| Draw   | Strokes   | Pragmatic.Imaging |   376.94 μs | 1.867 μs | 1.559 μs |         - |
| Draw   | Strokes   | SkiaSharp         |   858.45 μs | 2.844 μs | 2.660 μs |         - |
| Draw   | Dashes    | Pragmatic.Imaging |   408.47 μs | 1.603 μs | 1.339 μs |         - |
| Draw   | Dashes    | SkiaSharp         |   623.16 μs | 5.189 μs | 4.853 μs |         - |
| Draw   | Clip      | Pragmatic.Imaging |   815.13 μs | 4.119 μs | 3.652 μs |         - |
| Draw   | Clip      | SkiaSharp         | 1,154.93 μs | 8.239 μs | 7.706 μs |         - |
| Draw   | Gradients | Pragmatic.Imaging |   902.16 μs | 5.892 μs | 5.223 μs |         - |
| Draw   | Gradients | SkiaSharp         | 1,657.77 μs | 4.852 μs | 4.539 μs |         - |
| Draw   | Text      | Pragmatic.Imaging |    90.17 μs | 0.732 μs | 0.684 μs |         - |
| Draw   | Text      | SkiaSharp         |   320.95 μs | 1.239 μs | 1.159 μs |     800 B |

## Reading

- **Time: Pragmatic.Imaging is faster in every scene.** Its draw takes, of SkiaSharp's time: Shapes 0.36, Strokes 0.44,
  Dashes 0.66, Clip 0.71, Gradients 0.54, Text 0.28.
- **Managed allocations: none in any scene.** The run before this commit,
  [47177375554](https://github.com/pragmatic-design/Pragmatic.Design/actions/runs/47177375554), on an AMD EPYC 7763,
  allocated 352 B (Shapes), 9,800 B (Strokes), 22,120 B (Dashes), 1,560 B (Clip), 728 B (Gradients) and 2,808 B (Text)
  per draw, more than SkiaSharp in every scene. SkiaSharp allocates 800 B in Text.
- **What the allocation column does not see.** BenchmarkDotNet counts managed memory only. Skia keeps its working memory
  in native code; Pragmatic.Imaging keeps what a draw works in for the next draw on the same thread, and its clip mask in
  native memory from the pool its pixel buffers use.
- **Two runs on two CPUs do not compare.** Gradients took 839 μs in the earlier run and 902 μs here, on different
  machines; the ratio to SkiaSharp within each run is the reading, 0.51 there and 0.54 here.
- **Not covered:** the static JIT and Native AOT. This run measures the tiered JIT on .NET 10 only.
