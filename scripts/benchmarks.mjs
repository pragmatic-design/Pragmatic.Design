#!/usr/bin/env node
/**
 * Benchmarks in CI: the allocation ratchet, and timings compared A/B in the same job.
 *
 * Why two different treatments. `Allocated` from `[MemoryDiagnoser]` is a property of the code path,
 * so it holds on a noisy shared runner and can fail a run, against a committed baseline, the way the
 * ratchets in `scripts/check.mjs` do. Time is not: a shared runner varies by 10–20% from one run to the
 * next, so timings are only ever compared base against head, built and run on the same VM in the same
 * job, and reported as ratios. Never against a stored history, and never failing anything.
 *
 * ⚠️ The allocations are read from full jobs, never from a cold or dry one: a first call allocates what
 * a warmed-up one does not (21.55 KB cold against 20.17 KB warmed, measured on the endpoint benchmark),
 * and a ratchet fed that would fail on the warmup rather than on the code.
 *
 * A pull request runs the head alone (`--head-only`): the ratchet reads only the head, and the base side,
 * built again by BenchmarkDotNet and run as long, was there for the timings alone. They come from the
 * nightly run, or from running the workflow by hand on a branch.
 *
 *   node scripts/benchmarks.mjs ci --head <checkout> --base <checkout> --out <dir> [--changed-only] [--head-only]
 *   node scripts/benchmarks.mjs allocations --results <dir> [--update]
 *   node scripts/benchmarks.mjs ab --base <dir> --head <dir>
 */
import { spawnSync } from 'node:child_process';
import { appendFileSync, existsSync, mkdirSync, readdirSync, readFileSync, renameSync, rmSync, writeFileSync } from 'node:fs';
import { basename, dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { confirmOnRemeasure, remeasureFilters } from './benchmark-remeasure.mjs';
import { belongsTo, classesFromList, filtersFor, readCheckout, selectBenchmarks } from './benchmark-selection.mjs';

/**
 * What runs. Each suite with its own jobs, so that a base checkout that knows nothing of this script
 * runs the same thing as the head: Logging's `all` takes no BenchmarkDotNet arguments on an older
 * checkout, and gets the same default job either way.
 */
export const SUITES = [
  {
    name: 'Logging',
    project: 'Pragmatic.Logging/benchmarks/Pragmatic.Logging.Benchmarks/Pragmatic.Logging.Benchmarks.csproj',
    command: ['all'],
  },
  {
    name: 'Result',
    project: 'Pragmatic.Result/benchmarks/Pragmatic.Result.Benchmarks/Pragmatic.Result.Benchmarks.csproj',
    command: [],
  },
  {
    name: 'Endpoints',
    project: 'Pragmatic.Endpoints/benchmarks/Pragmatic.Endpoints.Benchmarks/Pragmatic.Endpoints.Benchmarks.csproj',
    command: [],
  },
  {
    name: 'Documents',
    project: 'Pragmatic.Documents/benchmarks/Pragmatic.Documents.Benchmarks/Pragmatic.Documents.Benchmarks.csproj',
    command: [],
  },
  {
    name: 'Imaging',
    project: 'Pragmatic.Imaging/benchmarks/Pragmatic.Imaging.Benchmarks/Pragmatic.Imaging.Benchmarks.csproj',
    command: [],
  },
  {
    name: 'Persistence',
    project: 'Pragmatic.Persistence/benchmarks/Pragmatic.Persistence.Benchmarks/Pragmatic.Persistence.Benchmarks.csproj',
    command: [],
  },
  {
    name: 'Configuration',
    project: 'Pragmatic.Configuration/benchmarks/Pragmatic.Configuration.Benchmarks/Pragmatic.Configuration.Benchmarks.csproj',
    command: [],
  },
];

/**
 * How long BenchmarkDotNet may take to build its copy of a suite, in seconds (#514).
 *
 * ⚠️ Its default is 120 s. It builds the whole graph again, the source generator included, in Release with `/m:1` and no shared
 * compilation, and the Endpoints and Persistence suites go past that on the runner: the build is killed, BenchmarkDotNet exits 0, and ten
 * classes measured nothing on every pull request that changed the generator. The `notRun` check (#183) is what reported it, and stays.
 */
export const BUILD_TIMEOUT_SECONDS = 900;

/**
 * The iteration counts of a pull request's run, against BenchmarkDotNet's default job on the nightly run.
 *
 * The default job runs until its error is small, about 20 s a benchmark on the runner: the classes a JPEG change reached took 36 minutes
 * a side (#1090), and the job held the merge for 75. A pull request's timings are a ratio between two sides that never fails the run,
 * and its allocations come from the memory diagnoser's own pass, which these counts do not change; the nightly run keeps the default.
 *
 * ⚠️ Options, not `--job short`: an option changes the job a class declares (`[SimpleJob]`, a `Config`), where `--job` adds a second
 * job beside it, and those classes then run twice.
 */
export const PULL_REQUEST_COUNTS = { '--launchCount': 1, '--warmupCount': 3, '--iterationCount': 5 };

/** A suite's arguments to BenchmarkDotNet, for every benchmark (`*`) or the filters of a selection; `short` on a pull request. */
export function suiteArgs(suite, filters = ['*'], { short = false } = {}) {
  const counts = short ? Object.entries(PULL_REQUEST_COUNTS).flatMap(([option, value]) => [option, String(value)]) : [];
  return [...suite.command, '--filter', ...filters, '--exporters', 'json', '--buildTimeout', String(BUILD_TIMEOUT_SECONDS), ...counts];
}

export const BASELINE = 'benchmarks/allocation-baseline.json';

/**
 * How many bytes per operation a benchmark may move without failing the ratchet.
 *
 * One more allocation is at least 24 bytes on x64 (an object header and a method table pointer), so 16
 * still catches it, and leaves room for the averaging of benchmarks that run many operations per
 * invocation and report a fraction.
 *
 * ⚠️ Only on a BenchmarkDotNet that recognises the runtime: one that does not reports 0 for any measured
 * iteration of 8 KB or less, and there no tolerance catches anything (`RUNTIMES_BY_BENCHMARKDOTNET`, #1012).
 */
export const TOLERANCE_BYTES = 16;

/**
 * The share of its baseline a large benchmark may move, when that is more than `TOLERANCE_BYTES`.
 *
 * Allocations are deterministic per code path, not per byte: serialising a large document grows pooled
 * buffers by amounts that, averaged over a handful of operations, are not the same from run to run.
 * Over three runs on the runner the widest move was 270 B on 483 KB (0.056%). A quarter of a percent
 * is four and a half times that (1,207 B there), and still fails on sixty allocations of 24 B on that
 * document, so on anything allocated per element of it.
 */
export const TOLERANCE_SHARE = 0.0025;

/**
 * The benchmarks whose allocations are not deterministic for their code path, each with the share of its
 * baseline it may move. Every entry states the spread measured on the runner; the share covers that and
 * nothing more.
 *
 * `Scopes_Blocking_ConcurrentRequests` reproduces sync-over-async under load: each query blocks on a
 * `Task.Run`, and a wait that outlasts its spin allocates a wait handle, so the bytes follow how many
 * waits the pool left unfinished. Eight runs on the runner gave 134,841 to 145,159 B per operation on a
 * baseline of 134,859, a spread of 7.65% (#227); 8% is 10,789 B. The Pragmatic code it runs is
 * `DefaultUserScopeResolver`, which its direct twin also runs, at 27,832 B in all eight runs and under
 * the ordinary tolerance.
 *
 * The adapter's `GridFilterBenchmarks` row runs EF Core: nineteen samples over nine runs on the runner
 * (#298), 47,988 to 48,226 B, 0.50%. Ten more on BenchmarkDotNet 0.15.8 (#1016) gave 48,129 to 48,137 B
 * but for one measurement, which is in `ONE_OFF_BYTES`.
 */
export const ROW_TOLERANCES = {
  'Pragmatic.Endpoints.Benchmarks.Authorization.ScopeResolutionBenchmarks.Scopes_Blocking_ConcurrentRequests': 0.08,
  'Pragmatic.Persistence.Benchmarks.GridFilterBenchmarks.Search_PrimeNGAdapter': 0.005,
};

/**
 * The benchmarks measured for their time and not judged on their allocations: they have no baseline, and
 * whatever they allocate passes. A row belongs here only when its bytes measure something that is not
 * Pragmatic code, so that no share could both hold it and catch a change in ours.
 *
 * `Search_ValueAsConstant` is the filter form the grid adapters stopped building in #192: every operation
 * compiles a new query into EF Core's cache, and what that costs follows the cache's state. On the runner
 * 113,875 to 114,623 B over nineteen samples (#298), then 115,033 B against a baseline of 113,810 (run
 * 47395738181); locally 113,655 to 115,325 B over six launches of the same 512 operations, a spread of
 * 1.47% (#1016). The Pragmatic code it runs is the same as the adapter's row, which stays judged.
 *
 * `EncodeAvif_Native` allocates ravif's file, and ravif cuts the 2 MP image into as many tiles as the host
 * has threads: 11,472 B on the four-thread runner, 15,224 on a 32-thread machine (#1039). The managed row
 * beside it, whose file is the same on every host, stays judged.
 *
 * The `DecodeAvif*_Magick` rows run only Magick.NET, the independent decoder the managed one is timed against
 * (#1042). On the calling thread the 2 MP decode allocated 7,684,424 B in one local run and 7,684,376 and
 * 7,683,672 in two others, with nothing changed. The managed rows beside them stay judged.
 */
export const ALLOCATIONS_NOT_JUDGED = new Set([
  'Pragmatic.Persistence.Benchmarks.GridFilterBenchmarks.Search_ValueAsConstant',
  'Pragmatic.Imaging.Benchmarks.AvifBenchmarks.EncodeAvif_Native',
  'Pragmatic.Imaging.Benchmarks.AvifBenchmarks.DecodeAvif_Magick',
  'Pragmatic.Imaging.Benchmarks.AvifBenchmarks.DecodeAvifPhoto_Magick',
]);

/**
 * The benchmarks that allocate a fixed amount once per measurement, on top of what each operation does,
 * with an upper bound on that amount in bytes. BenchmarkDotNet divides it by the operations it chose to
 * run, and it chooses fewer on a slower runner, so the row moves from run to run on the same code; the
 * tolerance is that bound over the operations the row was measured on, and falls to the ordinary one
 * where they are many.
 *
 * STJ's serializer under the host's options, on the runner (#298): on canada.json 1,218 B over 16
 * operations, 1,156 to 1,165 over 32 and 1,134 to 1,139 over 64; on citm_catalog.json 1,138 over 64 and
 * 1,113 over 1,024. Both fit a fixed 1.5 to 1.8 KB. Locally, with the invocation count forced, canada.json
 * gave 1,252 to 1,291 B over 8 and 1,123 over 128, and twitter.json 2,580 to 2,619 over 8 and 2,451 over
 * 128, with forced collections off, with tiered compilation off and after 30 warmup iterations alike: not
 * the array pool, not the JIT, not a cold start. STJ's fast path, on the same documents, measures 0 B.
 * Where it comes from inside the serializer is not known.
 *
 * The imaging rows below are the other case: not every measurement, but any one of them. BenchmarkDotNet
 * 0.15.8 reads `GC.GetTotalAllocatedBytes(precise: true)`, which counts every thread of the process, and
 * these rows measure few operations, one to fifteen on the slowest, so what another thread allocates while
 * a measurement is open is divided by almost nothing. Ten samples on the runner, five runs at one commit
 * (#1011): every imaging row identical to the byte in all ten, except the native pipeline, 20,096 B in nine
 * and 22,563 in one, 12,335 B more in one measurement of 5 operations (and 1 B on two native rows, once
 * each). Before that, on 0.14.0, 18,876 B over 13 operations on the native contrast and about 13 KB on the
 * managed blur, on rows that allocate 0 and 104. The bound is the largest of those. The thread is not known;
 * the benchmarked code is ruled out, being the same in the nine samples that measured nothing more. Listed
 * are the rows whose tolerance it raises, over the fewest operations measured on the runner; what they
 * allocate is held to the byte on the calling thread by `TheBenchmarkedOperationsAllocateWhatTheyDidTests`
 * in Pragmatic.Imaging.Tests, which this allowance cannot hide from.
 */
export const ONE_OFF_BYTES = {
  'Pragmatic.Endpoints.Benchmarks.ResponseSerializationBenchmarks_Canada.Root_.Host_GeneratedMetadata': 2048,
  'Pragmatic.Endpoints.Benchmarks.ResponseSerializationBenchmarks_Canada.Root_.Host_Reflection': 2048,
  'Pragmatic.Endpoints.Benchmarks.ResponseSerializationBenchmarks_CitmCatalog.Root_.Host_GeneratedMetadata': 2048,
  'Pragmatic.Endpoints.Benchmarks.ResponseSerializationBenchmarks_CitmCatalog.Root_.Host_Reflection': 2048,
  'Pragmatic.Endpoints.Benchmarks.ResponseSerializationBenchmarks_Twitter.Root_.Host_GeneratedMetadata': 2048,
  'Pragmatic.Endpoints.Benchmarks.ResponseSerializationBenchmarks_Twitter.Root_.Host_Reflection': 2048,
  // Every operation row, not only the ones it has hit so far: the event moves between rows from one run to the
  // next. On #1117 it read 12,336 B in one measurement on Composite_Managed (64 operations), then, on the
  // rerun with nothing changed, on Affine_Managed (6) and Mask_Managed (64) (Benchmarks run 47458357288).
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Affine_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.BlurHashDecode_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.BlurHash_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Blur_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Blur_Native': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Brightness_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Brightness_Native': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Composite_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Contrast_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Contrast_Native': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Convolve_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Crop_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Crop_Native': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Curves_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.DifferenceHash_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.DominantColours_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.FlipHorizontal_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.FlipHorizontal_Native': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Gamma_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Grayscale_Managed': 18_876,
  // 338,944 B over 64 operations on the base side, 351,280 on the head side, 12,336 B more with the histogram's
  // code the same on both (Benchmarks run 47055118445).
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Histogram_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Grayscale_Native': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.HueRotate_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Invert_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Levels_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Mask_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Median_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Pad_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.PerceptualHash_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Perspective_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Rotate90_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Rotate90_Native': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.RotateAny_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Saturate_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Sepia_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Sharpen_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Sharpen_Native': 18_876,
  // Added after the list was written and missed by it: 0 B on the base side, 96 B on the head side, the
  // 12,336 B over about 128 operations, with the code the same on both (Benchmarks run 48342249402, attempt 2).
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.SmartCropAttention_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.SmartCropEntropy_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Sobel_Managed': 18_876,
  // 0 B on the base side, 12,336 B over 128 operations on the head side, with the code the same on both
  // (Benchmarks run 46916231581).
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Threshold_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.ThumbHashDecode_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.ThumbHash_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Tint_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Trim_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.UnsharpMask_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Watermark_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.UploadPathBenchmarks.Decode_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.UploadPathBenchmarks.Decode_Native': 18_876,
  'Pragmatic.Imaging.Benchmarks.UploadPathBenchmarks.Encode_Native': 18_876,
  'Pragmatic.Imaging.Benchmarks.UploadPathBenchmarks.Pipeline_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.UploadPathBenchmarks.Pipeline_Native': 18_876,
  'Pragmatic.Imaging.Benchmarks.UploadPathBenchmarks.Resize_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.UploadPathBenchmarks.Resize_Native': 18_876,
  'Pragmatic.Imaging.Benchmarks.UploadPathBenchmarks.Thumbnail_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.UploadPathBenchmarks.Thumbnail_Native': 18_876,
  // The WebP rows (#853) are as slow, and the native lossless decode, 40 B in every other measurement,
  // read 1,411 B in one runner run (Benchmarks run 45725729703) with its code unchanged.
  'Pragmatic.Imaging.Benchmarks.WebPBenchmarks.DecodeWebPLossless_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.WebPBenchmarks.DecodeWebPLossless_Native': 18_876,
  'Pragmatic.Imaging.Benchmarks.WebPBenchmarks.DecodeWebPLossy_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.WebPBenchmarks.DecodeWebPLossy_Native': 18_876,
  'Pragmatic.Imaging.Benchmarks.WebPBenchmarks.EncodeWebPLossless_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.WebPBenchmarks.EncodeWebPLossless_Native': 18_876,
  'Pragmatic.Imaging.Benchmarks.WebPBenchmarks.EncodeWebPLosslessSmallest_LibWebP': 18_876,
  'Pragmatic.Imaging.Benchmarks.WebPBenchmarks.EncodeWebPLosslessSmallest_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.WebPBenchmarks.EncodeWebPLossy_LibWebP': 18_876,
  'Pragmatic.Imaging.Benchmarks.WebPBenchmarks.EncodeWebPLossy_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.WebPBenchmarks.EncodeWebPLossyPhoto_LibWebP': 18_876,
  'Pragmatic.Imaging.Benchmarks.WebPBenchmarks.EncodeWebPLossyPhoto_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.WebPBenchmarks.EncodeWebPLossySmall_LibWebP': 18_876,
  'Pragmatic.Imaging.Benchmarks.WebPBenchmarks.EncodeWebPLossySmall_Managed': 18_876,
  // The AVIF encodes (#1039) take 130 to 800 ms, a handful of operations a measurement.
  'Pragmatic.Imaging.Benchmarks.AvifBenchmarks.EncodeAvif_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.AvifBenchmarks.EncodeAvifPhoto_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.AvifBenchmarks.EncodeAvifPhoto_Native': 18_876,
  'Pragmatic.Imaging.Benchmarks.AvifBenchmarks.EncodeAvifSmall_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.AvifBenchmarks.EncodeAvifSmall_Native': 18_876,
  // The AVIF decodes (#1042) take 30 to 135 ms, as few operations a measurement.
  'Pragmatic.Imaging.Benchmarks.AvifBenchmarks.DecodeAvif_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.AvifBenchmarks.DecodeAvifPhoto_Managed': 18_876,
  // The PNG8 rows measure six operations of about 96 ms. With the code the same on both sides, the dithered
  // encode read 522,120 B in one measurement and 524,176 in the other (Benchmarks run 46858100398): 12,336 B
  // more over six operations, and 522,120 on the calling thread.
  'Pragmatic.Imaging.Benchmarks.Png8Benchmarks.EncodePng8Photo_Managed': 18_876,
  'Pragmatic.Imaging.Benchmarks.Png8Benchmarks.EncodePng8PhotoDithered_Managed': 18_876,
  // The adapter's search, ten samples on the runner at one commit (#1016): 48,129 to 48,137 B per operation
  // in nine, 48,441 over 4,096 operations in one, with the row's code the same on both sides of that run. Six
  // local launches allocated 201,301,096 B over 4,096 operations in each, to the byte. The bound is that one
  // measurement, 312 B × 4,096; #1153 saw main at 48,433 B on the same row, inside it.
  'Pragmatic.Persistence.Benchmarks.GridFilterBenchmarks.Search_PrimeNGAdapter': 1_277_952,
  // The native bilevel TIFF decode takes about 300 ms. With the code the same on both sides, both read 128 B
  // over two operations (Benchmarks run 46884983480), 64 B against a baseline of 40.
  'Pragmatic.Imaging.Benchmarks.TiffBenchmarks.DecodeTiffBilevel_Native': 18_876,
};

/**
 * The bytes a benchmark with this baseline may move without failing, measured over `operations`
 * (unknown when 0).
 */
export function toleranceFor(base, name = '', operations = 0) {
  const oneOff = operations > 0 ? (ONE_OFF_BYTES[name] ?? 0) / operations : 0;
  return Math.max(TOLERANCE_BYTES, base * (ROW_TOLERANCES[name] ?? TOLERANCE_SHARE), oneOff);
}

// ── Reading BenchmarkDotNet's output ────────────────────────────────────────────────────────────

/**
 * The newest .NET each BenchmarkDotNet version recognises, read in its `CoreRuntime.FromVersion`.
 *
 * ⚠️ A runtime BenchmarkDotNet does not recognise gets `RuntimeMoniker.NotRecognized`, which sorts before
 * .NET Core 2.0, and `GcStats.GetBytesAllocatedPerOperation` then applies that runtime's workaround: a
 * measured iteration that allocates no more than the allocation quantum (about 8 KB) is reported as 0. On
 * 0.14.0, which stops at .NET 9, `Blur_Managed` allocated 1,592 B over 11 operations and the ratchet read 0;
 * on the runner the same row jumped to 1,416 B the time something else in the process pushed its iteration
 * past 8 KB (#1011, #1012). A version goes in here only after its source has been read.
 */
export const RUNTIMES_BY_BENCHMARKDOTNET = {
  '0.14.0': 9,
  '0.15.8': 10,
};

/** The BenchmarkDotNet the suites use, from `Directory.Packages.props`; a test holds the two together. */
export const KNOWN_BENCHMARKDOTNET = '0.15.8';

/**
 * The reports under `dir` whose BenchmarkDotNet does not recognise the runtime they ran on, or does not
 * say: their allocations cannot be trusted below 8 KB per iteration, so the ratchet refuses them.
 */
export function blindReports(dir) {
  const blind = [];
  for (const file of filesEndingWith(dir, '-report-full-compressed.json')) {
    const host = JSON.parse(readFileSync(file, 'utf8')).HostEnvironmentInfo ?? {};
    const newest = RUNTIMES_BY_BENCHMARKDOTNET[host.BenchmarkDotNetVersion];
    const major = Number(/^\.NET (\d+)\./.exec(host.RuntimeVersion ?? '')?.[1]);
    if (newest === undefined || !(major <= newest)) {
      blind.push({ report: basename(file, '-report-full-compressed.json'), benchmarkDotNet: host.BenchmarkDotNetVersion, runtime: host.RuntimeVersion });
    }
  }
  return blind;
}

/** Every file under `dir` whose name ends with `suffix`, recursively. */
export function filesEndingWith(dir, suffix) {
  if (!existsSync(dir)) return [];
  const found = [];
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const path = join(dir, entry.name);
    if (entry.isDirectory()) found.push(...filesEndingWith(path, suffix));
    else if (entry.name.endsWith(suffix)) found.push(path);
  }
  return found;
}

/**
 * Bytes allocated per operation, by benchmark, from the JSON reports under `dir`.
 *
 * A benchmark reported twice (two jobs of one class) keeps its larger figure: the ratchet asks whether
 * anything allocates more, and the larger one is the one that can answer yes.
 */
export function allocationsFromJson(dir) {
  return Object.fromEntries(Object.entries(memoryFromJson(dir)).map(([name, m]) => [name, m.bytes]));
}

/**
 * How many operations each figure of `allocationsFromJson` was averaged over, as BenchmarkDotNet reports
 * them (`TotalOperations`); a benchmark whose report gives none is left out.
 */
export function operationsFromJson(dir) {
  return Object.fromEntries(
    Object.entries(memoryFromJson(dir))
      .filter(([, m]) => typeof m.operations === 'number')
      .map(([name, m]) => [name, m.operations]),
  );
}

function memoryFromJson(dir) {
  const measured = {};
  for (const file of filesEndingWith(dir, '-report-full-compressed.json')) {
    const report = JSON.parse(readFileSync(file, 'utf8'));
    const reportName = basename(file, '-report-full-compressed.json');
    for (const b of report.Benchmarks ?? []) {
      const bytes = b.Memory?.BytesAllocatedPerOperation;
      if (typeof bytes !== 'number') continue;
      const name = benchmarkName(b, reportName);
      if (bytes >= (measured[name]?.bytes ?? 0)) measured[name] = { bytes, operations: b.Memory.TotalOperations };
    }
  }
  return measured;
}

/**
 * The benchmark's FullName, with the type named as its report file names it. The two agree for a plain
 * class; for a generic one FullName carries only the type argument's simple name, so
 * `ResponseSerializationBenchmarks<Root>` stood for three documents, and the report name
 * (`ResponseSerializationBenchmarks_Twitter.Root_`) is what tells them apart.
 */
function benchmarkName(benchmark, reportName) {
  const type = `${benchmark.Namespace}.${benchmark.Type}`;
  return benchmark.FullName.startsWith(type)
    ? reportName + benchmark.FullName.slice(type.length)
    : benchmark.FullName;
}

const TIME_UNITS = { ns: 1, 'μs': 1e3, 'µs': 1e3, us: 1e3, ms: 1e6, s: 1e9 };

/** A BenchmarkDotNet time cell ("1,093.9 μs") in nanoseconds, or null for "NA" and the like. */
export function parseTime(cell) {
  const m = /^\s*([\d,.]+)\s*(ns|μs|µs|us|ms|s)\s*$/.exec(cell ?? '');
  if (!m) return null;
  return Number(m[1].replaceAll(',', '')) * TIME_UNITS[m[2]];
}

/**
 * One CSV line in cells. BenchmarkDotNet separates with the culture's list separator (';' on an Italian
 * Windows, ',' on the Linux runner) and quotes a cell that contains it, as in "1,151.8 ns".
 */
function splitCsvLine(line, separator) {
  const cells = [];
  let cell = '';
  let quoted = false;
  for (let i = 0; i < line.length; i++) {
    const c = line[i];
    if (quoted) {
      if (c === '"' && line[i + 1] === '"') (cell += '"', i++);
      else if (c === '"') quoted = false;
      else cell += c;
    } else if (c === '"') quoted = true;
    else if (c === separator) (cells.push(cell), (cell = ''));
    else cell += c;
  }
  cells.push(cell);
  return cells;
}

/** The rows of a BenchmarkDotNet CSV summary: Method, Job and the mean in nanoseconds. */
export function rowsFromCsv(text) {
  const [header, ...rest] = text.split(/\r?\n/).filter((l) => l.length > 0);
  // The header is always "Method" and then the separator.
  const separator = header?.charAt('Method'.length);
  if (!separator) return [];
  const columns = splitCsvLine(header, separator);
  const lines = rest.map((line) => splitCsvLine(line, separator));
  const at = (name) => columns.indexOf(name);
  const [method, job, mean] = [at('Method'), at('Job'), at('Mean')];
  if (method < 0 || mean < 0) return [];

  // Parameter columns, when a benchmark has them, sit between the job's settings and Mean; they are
  // what tells two rows of one method apart.
  const parameters = columns
    .map((name, i) => ({ name, i }))
    .filter(({ i }) => i > (job < 0 ? method : job) && i < mean && !JOB_COLUMNS.has(columns[i]));

  return lines.map((cells) => {
    const params = parameters.map(({ name, i }) => `${name}=${cells[i]}`).join(',');
    return {
      method: cells[method] + (params ? `(${params})` : ''),
      job: job < 0 ? '' : cells[job],
      meanNs: parseTime(cells[mean]),
    };
  });
}

// The job characteristics BenchmarkDotNet writes into every CSV row, which are not parameters.
const JOB_COLUMNS = new Set([
  'AnalyzeLaunchVariance', 'EvaluateOverhead', 'MaxAbsoluteError', 'MaxRelativeError', 'MinInvokeCount',
  'MinIterationTime', 'OutlierMode', 'Affinity', 'EnvironmentVariables', 'Jit', 'LargeAddressAware',
  'Platform', 'PowerPlanMode', 'Runtime', 'AllowVeryLargeObjects', 'Concurrent', 'CpuGroups', 'Force',
  'HeapAffinitizeMask', 'HeapCount', 'NoAffinitize', 'RetainVm', 'Server', 'Arguments',
  'BuildConfiguration', 'Clock', 'EngineFactory', 'NuGetReferences', 'Toolchain', 'IsMutator',
  'InvocationCount', 'IterationCount', 'IterationTime', 'LaunchCount', 'MaxIterationCount',
  'MaxWarmupIterationCount', 'MemoryRandomization', 'MinIterationCount', 'MinWarmupIterationCount',
  'RunStrategy', 'UnrollFactor', 'WarmupCount',
]);

/** Mean times by "report | method | job", from the CSV summaries under `dir`. */
export function timesFromCsv(dir) {
  const times = {};
  for (const file of filesEndingWith(dir, '-report.csv')) {
    const report = basename(file, '-report.csv');
    for (const row of rowsFromCsv(readFileSync(file, 'utf8'))) {
      if (row.meanNs !== null) times[`${report} | ${row.method} | ${row.job}`] = row.meanNs;
    }
  }
  return times;
}

// ── The allocation ratchet ──────────────────────────────────────────────────────────────────────

/**
 * Compares measured allocations with the baseline.
 *
 * - `regressions`: allocates more than the baseline, beyond the tolerance. Fails.
 * - `unbaselined`: measured, with no baseline. Fails: a new benchmark gets a baseline in the same change.
 * - `improvements`: allocates less, beyond the tolerance. Passes, and asks for the baseline to come down.
 * - `missing`: in the baseline, not measured. Fails: BenchmarkDotNet exits 0 when it cannot build a
 *   benchmark, so one that did not run is only visible here. A benchmark removed or renamed takes its
 *   baseline entry with it in the same change.
 * - `notRun`: a class the suite lists for this run that measured nothing. Fails, for the same reason,
 *   and it also catches a class that has no baseline to go missing from: one new, or one BenchmarkDotNet
 *   skipped because its setup threw, every night since it was added (#183).
 *
 * `classes`, on a partial run, are the classes that ran: the baseline of every other class is not
 * looked at, since nothing measured it. `listed` are the classes the suites list for the run, the
 * selected ones on a partial run and every one on a full run, where `classes` is null. `operations` are
 * what each measurement was averaged over (`operationsFromJson`), which the rows in `ONE_OFF_BYTES` need.
 * `blind` are the reports `blindReports` refuses: any one fails the run, whatever its figures say.
 */
export function compareAllocations(measured, baseline, classes = null, listed = classes, operations = {}, blind = []) {
  const result = { regressions: [], unbaselined: [], improvements: [], missing: [], notRun: [], blind };
  const judged = classes === null
    ? baseline
    : Object.fromEntries(Object.entries(baseline).filter(([name]) => classes.some((c) => belongsTo(name, c))));
  for (const [name, bytes] of Object.entries(measured).sort()) {
    if (ALLOCATIONS_NOT_JUDGED.has(name)) continue;
    const base = judged[name];
    if (base === undefined) result.unbaselined.push({ name, bytes });
    else if (bytes > base + toleranceFor(base, name, operations[name])) result.regressions.push({ name, bytes, base });
    else if (bytes < base - toleranceFor(base, name, operations[name])) result.improvements.push({ name, bytes, base });
  }
  for (const name of Object.keys(judged).sort()) {
    if (!(name in measured) && !ALLOCATIONS_NOT_JUDGED.has(name)) result.missing.push({ name, base: judged[name] });
  }
  for (const c of listed ?? []) {
    if (!Object.keys(measured).some((name) => belongsTo(name, c))) result.notRun.push({ name: c });
  }
  result.failed = result.regressions.length > 0 || result.unbaselined.length > 0 || result.missing.length > 0
    || result.notRun.length > 0 || result.blind.length > 0;
  return result;
}

/** The comparison, as the markdown the job summary shows. */
export function allocationReport(result, measuredCount) {
  const lines = ['## Allocations', ''];
  const row = (r) => `| \`${r.name}\` | ${r.base ?? '—'} B | ${r.bytes ?? '—'} B |`;
  // A row measured a second time (`confirmOnRemeasure`) carries `again`, and its table shows both figures.
  const againRow = (r) => `${row(r)} ${r.again === undefined ? '—' : `${r.again} B`} |`;
  const table = (title, items) => {
    if (items.length === 0) return;
    if (items.some((r) => 'again' in r)) {
      lines.push(`### ${title}`, '', '| Benchmark | Baseline | Measured | Measured again |', '|---|---:|---:|---:|', ...items.map(againRow), '');
    } else {
      lines.push(`### ${title}`, '', '| Benchmark | Baseline | Measured |', '|---|---:|---:|', ...items.map(row), '');
    }
  };

  if (result.blind?.length > 0) {
    lines.push(
      `**FAIL**: ${result.blind.length} report(s) from a BenchmarkDotNet that does not know the runtime it ran on, so it reports 0 for any iteration that allocates 8 KB or less (\`RUNTIMES_BY_BENCHMARKDOTNET\`, #1012).`,
      '',
      '| Report | BenchmarkDotNet | Runtime |',
      '|---|---|---|',
      ...result.blind.map((b) => `| \`${b.report}\` | ${b.benchmarkDotNet ?? '—'} | ${b.runtime ?? '—'} |`),
      '',
    );
  }
  lines.push(result.failed
    ? `**FAIL**: ${result.regressions.length} allocate more than the baseline, ${result.unbaselined.length} have no baseline, ${result.missing.length} in the baseline did not run, ${result.notRun.length} listed class(es) measured nothing, ${result.blind?.length ?? 0} report(s) from a BenchmarkDotNet blind to the runtime.`
    : measuredCount === 0
      ? '**FAIL**: no benchmark was measured.'
      : `**ok**: ${measuredCount} benchmark(s), none allocates more than the baseline (tolerance ${TOLERANCE_BYTES} B or ${TOLERANCE_SHARE * 100}%, whichever is larger; ${Object.keys(ROW_TOLERANCES).length} row(s) have their own share, in \`ROW_TOLERANCES\`, ${Object.keys(ONE_OFF_BYTES).length} a one-off allowance per measurement, in \`ONE_OFF_BYTES\`, and ${ALLOCATIONS_NOT_JUDGED.size} measured for time only, in \`ALLOCATIONS_NOT_JUDGED\`).`, '');
  table('Allocates more (fails)', result.regressions);
  table('Failed once, passed when measured again', result.cleared ?? []);
  table('No baseline (fails)', result.unbaselined);
  table('In the baseline, did not run (fails)', result.missing);
  table('Listed, measured nothing (fails)', result.notRun);
  table('Allocates less: lower the baseline', result.improvements);
  return lines.join('\n');
}

// ── A/B timing ──────────────────────────────────────────────────────────────────────────────────

/**
 * Below this a mean is the timer's resolution, not the code: BenchmarkDotNet reports 0.0000 ns for a
 * method it cannot tell from an empty one, and the ratio of two such means is noise, NaN or Infinity.
 */
const COMPARABLE_NS = 1;

/** Head against base, as ratios: the markdown the job summary shows. Never a verdict. */
export function abReport(baseTimes, headTimes) {
  const paired = Object.keys(headTimes).filter((k) => k in baseTimes).sort();
  const tooFast = paired.filter((k) => baseTimes[k] < COMPARABLE_NS || headTimes[k] < COMPARABLE_NS);
  const keys = paired.filter((k) => !tooFast.includes(k));
  const lines = [
    '## Timings, head against base',
    '',
    'Same runner, same job, each suite run once on each side with the order alternated between suites. '
      + 'A shared runner varies by 10–20% between runs, so a ratio inside that band says nothing; this '
      + 'table never fails the job.',
    '',
  ];
  const tooFastNote = tooFast.length > 0
    ? [`${tooFast.length} benchmark(s) under ${COMPARABLE_NS} ns on a side, too fast to compare: ${tooFast.map((k) => `\`${k}\``).join(', ')}.`]
    : [];
  if (keys.length === 0) {
    lines.push(paired.length === 0 ? 'No benchmark ran on both sides.' : 'No benchmark is slow enough on both sides to compare.');
    if (tooFastNote.length > 0) lines.push('', ...tooFastNote);
    return lines.join('\n');
  }

  lines.push('| Benchmark | Base | Head | Head / base |', '|---|---:|---:|---:|');
  let logSum = 0;
  for (const key of keys) {
    const ratio = headTimes[key] / baseTimes[key];
    logSum += Math.log(ratio);
    lines.push(`| ${key} | ${formatNs(baseTimes[key])} | ${formatNs(headTimes[key])} | ${ratio.toFixed(2)} |`);
  }
  lines.push('', `Geometric mean of the ratios over ${keys.length} benchmark(s): **${Math.exp(logSum / keys.length).toFixed(3)}**.`);
  if (tooFastNote.length > 0) lines.push('', ...tooFastNote);

  const onlyHead = Object.keys(headTimes).filter((k) => !(k in baseTimes));
  if (onlyHead.length > 0) lines.push('', `${onlyHead.length} benchmark(s) ran on the head only and are not compared.`);
  return lines.join('\n');
}

/**
 * The sides a suite runs on, in order. Both, alternated between suites so that a runner warming up or
 * slowing down over the job does not land on one side every time; the head alone when the timings are not
 * compared, since the base side measures nothing the ratchet reads.
 */
export function sidesFor(suiteIndex, { headOnly = false } = {}) {
  if (headOnly) return ['head'];
  return suiteIndex % 2 === 0 ? ['base', 'head'] : ['head', 'base'];
}

/** The timing section of the job summary: the A/B, or where the timings are when the head ran alone. */
export function timingReport({ headOnly = false, baseTimes = {}, headTimes = {} } = {}) {
  if (!headOnly) return abReport(baseTimes, headTimes);
  return [
    '## Timings',
    '',
    'Not compared on a pull request: only the head ran, which is all the allocation ratchet reads. The '
      + 'nightly run compares main against main; for a branch, run the workflow on it with `base` left at `main`.',
  ].join('\n');
}

function formatNs(ns) {
  if (ns >= 1e6) return `${(ns / 1e6).toFixed(3)} ms`;
  if (ns >= 1e3) return `${(ns / 1e3).toFixed(2)} μs`;
  return `${ns.toFixed(1)} ns`;
}

// ── Running the suites ──────────────────────────────────────────────────────────────────────────

/**
 * Runs one suite of one checkout from the project's own directory, then moves BenchmarkDotNet's
 * artifacts into `workDir`.
 *
 * ⚠️ The working directory is not a choice: BenchmarkDotNet finds the project to build its boilerplate
 * from by searching the working directory, and from anywhere else it builds nothing — and still exits 0
 * (the first run of the workflow, #55). Nor can `--artifacts` put the reports elsewhere, since a base
 * checkout's program may not pass its arguments on; moving them afterwards works for any checkout.
 */
function runSuite(checkout, suite, workDir, filters, short) {
  const project = resolve(checkout, suite.project);
  if (!existsSync(project)) return { ran: false, reason: 'not in this checkout' };

  const projectDir = dirname(project);
  const artifacts = join(projectDir, 'BenchmarkDotNet.Artifacts');
  rmSync(artifacts, { recursive: true, force: true });

  const r = spawnSync('dotnet', ['run', '-c', 'Release', '--project', project, '--', ...suiteArgs(suite, filters, { short })], {
    cwd: projectDir,
    stdio: 'inherit',
  });

  mkdirSync(workDir, { recursive: true });
  if (existsSync(artifacts)) renameSync(artifacts, join(workDir, 'BenchmarkDotNet.Artifacts'));
  return { ran: true, code: r.status ?? 1 };
}

/**
 * The selected classes the head's suite actually runs, from BenchmarkDotNet's `--list flat`: a class
 * the change reaches may be one the suite never runs (Logging's probes), and one the suite runs must
 * then measure something.
 */
function listSuite(checkout, suite, filters) {
  const project = resolve(checkout, suite.project);
  const r = spawnSync('dotnet', ['run', '-c', 'Release', '--project', project, '--', ...suite.command, '--list', 'flat', '--filter', ...filters], {
    cwd: dirname(project),
    encoding: 'utf8',
    maxBuffer: 64 * 1024 * 1024,
  });
  if (r.status !== 0) process.stderr.write(r.stdout + r.stderr);
  return { code: r.status ?? 1, classes: classesFromList(r.stdout ?? '') };
}

/**
 * Per suite, the filters to run with (`null` for a suite with nothing to run); the classes that run on a
 * partial run (`null` on a full one); and the classes the suites list for the run, each of which must
 * measure something.
 */
function plan(options, notes) {
  const everything = Object.fromEntries(SUITES.map((s) => [s.name, ['*']]));
  // A full run judged no class by itself: one BenchmarkDotNet skipped had nothing in the baseline to go
  // missing from, and the nightly run stayed green (#183). Listing every suite names each class.
  const listEverything = () => SUITES.flatMap((suite) => {
    const listed = listSuite(options.head, suite, ['*']);
    if (listed.code !== 0) throw new Error(`${suite.name}: listing the benchmarks exited ${listed.code}.`);
    return listed.classes;
  });
  if (!options['changed-only']) return { filters: everything, classes: null, listed: listEverything() };

  const selection = selectBenchmarks(readCheckout(options.head, SUITES), readCheckout(options.base, SUITES), SUITES);
  if (selection.all) {
    notes.push(`Every benchmark runs: ${selection.all}.`);
    return { filters: everything, classes: null, listed: listEverything() };
  }

  const filters = {};
  const classes = [];
  for (const suite of SUITES) {
    const s = selection.suites[suite.name];
    if (s.all) {
      notes.push(`${suite.name}: every benchmark runs, ${s.all}.`);
      filters[suite.name] = ['*'];
      // Every class of the suite is judged: listing everything names them.
      classes.push(...listSuite(options.head, suite, ['*']).classes);
      continue;
    }
    const listed = s.classes.length === 0 ? { code: 0, classes: [] } : listSuite(options.head, suite, filtersFor(s.classes));
    if (listed.code !== 0) throw new Error(`${suite.name}: listing the selected benchmarks exited ${listed.code}.`);
    const skipped = s.classes.filter((c) => !listed.classes.includes(c));
    if (skipped.length > 0) notes.push(`${suite.name}: reached, but not in the suite's run: ${skipped.map((c) => `\`${c}\``).join(', ')}.`);
    filters[suite.name] = listed.classes.length > 0 ? filtersFor(listed.classes) : null;
    classes.push(...listed.classes);
    notes.push(listed.classes.length > 0
      ? `${suite.name}: runs ${listed.classes.map((c) => `\`${c}\``).join(', ')}.`
      : `${suite.name}: nothing this change reaches.`);
  }
  notes.unshift('Partial run, for a pull request: only the classes the change reaches. The nightly run measures everything.');
  return { filters, classes, listed: classes };
}

function ci(options) {
  const out = resolve(options.out);
  const notes = [];
  let headFailed = false;
  const { filters, classes, listed } = plan(options, notes);

  const headOnly = options['head-only'];
  SUITES.forEach((suite, i) => {
    if (filters[suite.name] === null) return;
    for (const side of sidesFor(i, { headOnly })) {
      const r = runSuite(options[side], suite, join(out, side, suite.name), filters[suite.name], options['changed-only']);
      if (!r.ran) notes.push(`${suite.name} on ${side}: ${r.reason}.`);
      else if (r.code !== 0) {
        notes.push(`${suite.name} on ${side}: exited ${r.code}.`);
        if (side === 'head') headFailed = true;
      }
    }
  });

  const measured = allocationsFromJson(join(out, 'head'));
  const baseline = existsSync(join(options.head, BASELINE))
    ? JSON.parse(readFileSync(join(options.head, BASELINE), 'utf8'))
    : {};
  let allocations = compareAllocations(measured, baseline, classes, listed, operationsFromJson(join(out, 'head')), blindReports(join(out, 'head')));
  if (allocations.regressions.length > 0) {
    const again = remeasure(options, out, allocations.regressions.map((r) => r.name), listed, notes);
    if (again.headFailed) headFailed = true;
    allocations = confirmOnRemeasure(
      { ...allocations, blind: [...allocations.blind, ...again.blind] },
      again.measured,
      (name, base) => toleranceFor(base, name, again.operations[name]),
    );
  }
  const nothingToRun = classes !== null && classes.length === 0;

  // What the baseline would be if this run were accepted: uploaded with the reports, so a new or
  // lowered baseline is copied from a run on the runner rather than typed in from a laptop. On a
  // partial run it is the committed baseline with the classes that ran replaced, so it is whole. A row
  // that passed when measured again proposes its second figure, not the excursion.
  const proposed = classes === null
    ? { ...measured }
    : { ...Object.fromEntries(Object.entries(baseline).filter(([name]) => !classes.some((c) => belongsTo(name, c)))), ...measured };
  for (const r of allocations.cleared ?? []) proposed[r.name] = r.again;
  for (const name of ALLOCATIONS_NOT_JUDGED) delete proposed[name];
  mkdirSync(out, { recursive: true });
  writeFileSync(join(out, 'allocation-baseline.proposed.json'), JSON.stringify(sorted(proposed), null, 2) + '\n');

  const summary = [
    '# Benchmarks',
    '',
    ...(notes.length > 0 ? ['Runs:', '', ...notes.map((n) => `- ${n}`), ''] : []),
    nothingToRun ? '## Allocations\n\n**ok**: the change reaches no benchmark the suites run.' : allocationReport(allocations, Object.keys(measured).length),
    '',
    timingReport({ headOnly, baseTimes: timesFromCsv(join(out, 'base')), headTimes: timesFromCsv(join(out, 'head')) }),
    '',
  ].join('\n');

  if (process.env.GITHUB_STEP_SUMMARY) appendFileSync(process.env.GITHUB_STEP_SUMMARY, summary);
  console.log(summary);

  if (nothingToRun) return 0;
  return headFailed || allocations.failed || Object.keys(measured).length === 0 ? 1 : 0;
}

/**
 * Runs the rows that failed the ratchet once more on the head, each in the suite that measured it, with the same counts
 * (`benchmark-remeasure.mjs`, #1157). The reports go under `again/`, uploaded with the others.
 */
function remeasure(options, out, rows, listed, notes) {
  const againDir = join(out, 'again');
  let headFailed = false;
  for (const suite of SUITES) {
    const own = rows.filter((name) => name in allocationsFromJson(join(out, 'head', suite.name)));
    if (own.length === 0) continue;
    const r = runSuite(options.head, suite, join(againDir, suite.name), remeasureFilters(own, listed), options['changed-only']);
    const exit = !r.ran ? `, ${r.reason}` : r.code !== 0 ? `, exited ${r.code}` : '';
    notes.push(`${suite.name}: failed the ratchet, measured again: ${own.map((n) => `\`${n}\``).join(', ')}${exit}.`);
    if (exit) headFailed = true;
  }
  return {
    measured: allocationsFromJson(againDir),
    operations: operationsFromJson(againDir),
    blind: blindReports(againDir),
    headFailed,
  };
}

function sorted(object) {
  return Object.fromEntries(Object.entries(object).sort(([a], [b]) => a.localeCompare(b)));
}

function parseOptions(argv) {
  const options = {};
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i];
    if (!arg.startsWith('--')) continue;
    const next = argv[i + 1];
    options[arg.slice(2)] = next && !next.startsWith('--') ? (i++, next) : true;
  }
  return options;
}

function main(argv) {
  const [command, ...rest] = argv;
  const options = parseOptions(rest);

  switch (command) {
    case 'ci':
      return ci({
        head: resolve(options.head ?? '.'),
        base: resolve(options.base ?? '.'),
        out: options.out ?? 'artifacts/benchmarks',
        'changed-only': options['changed-only'] === true,
        'head-only': options['head-only'] === true,
      });

    case 'allocations': {
      const measured = allocationsFromJson(options.results);
      if (options.update) {
        writeFileSync(BASELINE, JSON.stringify(sorted(measured), null, 2) + '\n');
        console.log(`Wrote ${Object.keys(measured).length} baseline(s) to ${BASELINE}.`);
        return 0;
      }
      const baseline = existsSync(BASELINE) ? JSON.parse(readFileSync(BASELINE, 'utf8')) : {};
      const result = compareAllocations(measured, baseline, null, null, operationsFromJson(options.results), blindReports(options.results));
      console.log(allocationReport(result, Object.keys(measured).length));
      return result.failed ? 1 : 0;
    }

    case 'ab':
      console.log(abReport(timesFromCsv(options.base), timesFromCsv(options.head)));
      return 0;

    default:
      console.error('usage: node scripts/benchmarks.mjs ci|allocations|ab [options]');
      return 2;
  }
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  process.exit(main(process.argv.slice(2)));
}
