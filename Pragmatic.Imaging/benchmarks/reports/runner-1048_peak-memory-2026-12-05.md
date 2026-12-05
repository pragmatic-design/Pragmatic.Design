# Imaging libraries: peak memory under concurrency, 2026-12-05

Pragmatic.Imaging against SkiaSharp, Magick.NET and NetVips on two stages of `UploadPathBenchmarks`, with 1, 4 and 16
operations at once (#1048). One run of `.github/workflows/imaging-comparison.yml` on the CI runner:

- run: https://github.com/pragmatic-design/Pragmatic.Design/actions/runs/47545273706
- commit: `5e1707da58f327003b261b641a0e5567d6257a0f` (branch `feat/imaging-peak-memory`, on main after #1125)
- runner: GitHub's `ubuntu-latest`, Ubuntu 26.04.1, AMD EPYC 9V74 with 4 logical and 2 physical cores (as the timed run
  of the same workflow reports), .NET 10.0.15

A report of one day on one runner, never a baseline. Every number below is copied from the run's artifact. The libraries,
their versions and how each is driven are those of the [library comparison](runner-990_library-comparison-2026-11-29.md).

## Why this measure

BenchmarkDotNet's `Allocated` counts managed memory only. Pragmatic.Imaging keeps its pixels in native memory too, and the
other three libraries work almost entirely in native code, so that column cannot compare them. What a server pays is the
memory the process holds while requests run, native and managed together.

## How it is measured

`memory results/memory.md` in `Pragmatic.Imaging.Comparison.Benchmarks` (`Memory/LibraryMemory.cs`):

- The parent first checks every library's output, as before the timed run. It writes the inputs to files.
- Every library, stage and N runs in a process of its own, which holds that library only. Each child checks at the end
  that no assembly or native module of another library is loaded.
- The child runs the stage once, so JIT and first-use buffers are paid, collects, and reads its resident size: the
  **floor**. It resets the kernel's high-water mark there (`/proc/self/clear_refs`), starts N threads on a gate and
  releases them together. They take operations from one counter until the fixed number is done, each output checked
  against the size of the first.
- The **peak** is the kernel's `VmHWM` after the last operation: every page the process held at once, not a sample.
  **Operations/s** is the number of operations over the time from the release to the last.
- Every library runs one thread per operation (Magick.NET's `ResourceLimits.Thread = 1`, NetVips' `Concurrency = 1`, as
  in the timed run): the concurrency is the application's N requests, not a library's own parallelism inside one. The
  garbage collector is the runtime's default for a console process, workstation and concurrent; a host with server GC
  would hold more of the managed heap.

The stages:

- **Upload pipeline**: decode the 4 MP JPEG, thumbnail it into 400 x 300, encode at quality 85. 256 operations.
- **PNG round trip**: decode the 2 MP PNG and encode it at zlib level 1, the level the module writes. 32 operations.

## Upload pipeline, 256 operations

| Library | Workers | Floor (MB) | Peak (MB) | Peak above floor (MB) | Operations/s |
|---|---:|---:|---:|---:|---:|
| Pragmatic.Imaging | 1 | 44.5 | 65.3 | 20.8 | 95.5 |
| SkiaSharp | 1 | 39.1 | 50.3 | 11.2 | 74.2 |
| Magick.NET | 1 | 49.4 | 65.4 | 16.0 | 64.3 |
| NetVips | 1 | 47.9 | 67.0 | 19.1 | 87.9 |
| Pragmatic.Imaging | 4 | 44.6 | 72.2 | 27.6 | 211.9 |
| SkiaSharp | 4 | 39.2 | 58.4 | 19.2 | 213.7 |
| Magick.NET | 4 | 49.6 | 74.4 | 24.7 | 162.5 |
| NetVips | 4 | 48.1 | 128.5 | 80.5 | 219.9 |
| Pragmatic.Imaging | 16 | 44.4 | 97.8 | 53.3 | 203.1 |
| SkiaSharp | 16 | 39.2 | 81.8 | 42.6 | 215.7 |
| Magick.NET | 16 | 49.5 | 97.6 | 48.0 | 163.8 |
| NetVips | 16 | 47.9 | 301.4 | 253.6 | 226.6 |

## PNG 2 MP round trip at zlib level 1, 32 operations

| Library | Workers | Floor (MB) | Peak (MB) | Peak above floor (MB) | Operations/s |
|---|---:|---:|---:|---:|---:|
| Pragmatic.Imaging | 1 | 55.5 | 95.3 | 39.8 | 25.3 |
| SkiaSharp | 1 | 39.6 | 63.5 | 23.9 | 10.3 |
| Magick.NET | 1 | 56.7 | 92.3 | 35.6 | 6.4 |
| NetVips | 1 | 48.7 | 109.1 | 60.4 | 17.4 |
| Pragmatic.Imaging | 4 | 55.4 | 193.6 | 138.2 | 53.9 |
| SkiaSharp | 4 | 39.5 | 119.3 | 79.8 | 26.6 |
| Magick.NET | 4 | 56.5 | 149.7 | 93.2 | 17.1 |
| NetVips | 4 | 48.8 | 246.6 | 197.9 | 44.4 |
| Pragmatic.Imaging | 16 | 55.5 | 358.2 | 302.7 | 45.2 |
| SkiaSharp | 16 | 39.6 | 238.6 | 199.0 | 26.3 |
| Magick.NET | 16 | 56.7 | 342.3 | 285.6 | 17.2 |
| NetVips | 16 | 48.7 | 469.9 | 421.3 | 46.2 |

## Reading

- **The runner has two physical cores, so throughput stops rising after 4 workers.** From 4 to 16 workers every row keeps
  its rate within 4% but one, Pragmatic.Imaging's PNG round trip, which drops 16% (53.9 to 45.2 operations/s), while the
  memory above the floor still grows: 16 workers on this machine measure how much memory waiting requests hold, not more
  throughput.
- **Upload pipeline: Pragmatic.Imaging is the fastest on one thread and holds the most there; under concurrency it is
  second to NetVips, which grows the most.** On one thread it holds 20.8 MB above the floor at 95.5 operations/s, against
  19.1 MB for NetVips at 87.9 and SkiaSharp's 11.2 MB at 74.2. At 16 workers it holds 53.3 MB,
  against 42.6 for SkiaSharp, 48.0 for Magick.NET and 253.6 for NetVips. From 4 workers on, SkiaSharp, NetVips and
  Pragmatic.Imaging run at the same rate, 203 to 227 operations/s.
- **PNG round trip: Pragmatic.Imaging is the fastest at 1 and 4 workers, level with NetVips at 16, and holds more than
  SkiaSharp and Magick.NET from 4 workers.** It holds 138.2 MB above the floor at 4 workers and 302.7 MB at 16, against SkiaSharp's 79.8 and 199.0 and
  Magick.NET's 93.2 and 285.6; NetVips holds the most, 197.9 and 421.3. At 4 workers it runs 53.9 operations/s, against
  44.4 for NetVips, 26.6 for SkiaSharp and 17.1 for Magick.NET; at 16, 45.2 against NetVips' 46.2. Its peak above the
  floor at 16 workers is 18.9 MB per worker, for an image whose pixels take 7.7 MB.
- **The floors differ by up to 18 MB before any work** (39.1 MB for SkiaSharp's pipeline, 56.7 for Magick.NET's PNG): the
  runtime, the library's code and what the warm-up operation left pooled. Pragmatic.Imaging's PNG floor is 55.5 MB, 11 MB
  above its pipeline floor; the managed codecs keep their buffers pooled for the next image after the warm-up.
