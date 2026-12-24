/**
 * The benchmark ratchet and the A/B report, on report files written here.
 *
 * ⚠️ What this covers and what it does not. It proves the ratchet refuses one more allocation and a
 * benchmark with no baseline, lets the averaging noise through, and asks for a lower baseline; and that
 * the A/B report pairs the same benchmark on both sides and reads BenchmarkDotNet's time cells. It runs
 * no benchmark: that the workflow runs them, and that the ratchet goes red on a real allocation, is
 * proven by the workflow run (#55).
 *
 *   node --test scripts/benchmarks.test.mjs
 */
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { mkdirSync, mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import {
  BUILD_TIMEOUT_SECONDS,
  KNOWN_BENCHMARKDOTNET,
  ONE_OFF_BYTES,
  PULL_REQUEST_COUNTS,
  SUITES,
  suiteArgs,
  TOLERANCE_BYTES,
  abReport,
  allocationReport,
  allocationsFromJson,
  blindReports,
  compareAllocations,
  operationsFromJson,
  parseTime,
  rowsFromCsv,
  sidesFor,
  timesFromCsv,
  timingReport,
  toleranceFor,
} from './benchmarks.mjs';
import { confirmOnRemeasure, remeasureFilters } from './benchmark-remeasure.mjs';

test('one more allocation fails the ratchet', () => {
  const result = compareAllocations({ 'A.B.Log': 2368 + 24 }, { 'A.B.Log': 2368 });

  assert.equal(result.failed, true);
  assert.deepEqual(result.regressions, [{ name: 'A.B.Log', bytes: 2392, base: 2368 }]);
});

test('the averaging noise of a many-operation benchmark passes', () => {
  const result = compareAllocations({ 'A.B.HighVolume': 591 + TOLERANCE_BYTES }, { 'A.B.HighVolume': 591 });

  assert.equal(result.failed, false);
  assert.deepEqual(result.regressions, []);
});

// Three runner runs of the endpoint benchmarks moved by up to 270 B on a 483 KB document (0.056%):
// buffer growth averaged over a handful of operations, not a code change (#55).
test('a large benchmark moves by its run-to-run drift without failing, and fails on sixty allocations', () => {
  const baseline = { 'A.B.CitmCatalog': 482_837 };

  assert.equal(compareAllocations({ 'A.B.CitmCatalog': 482_837 + 270 }, baseline).failed, false);
  assert.equal(compareAllocations({ 'A.B.CitmCatalog': 482_837 + 60 * 24 }, baseline).failed, true);
});

// The blocking concurrent row on the runner, eight runs after #136: 134,841 to 145,159 B on a baseline
// of 134,859 (#227). Its direct twin, the same harness without the blocking wait, measured 27,832 B in
// all eight, and keeps the tolerance every other benchmark has.
test('a row whose allocations follow the scheduler moves by its measured spread, and no further', () => {
  const blocking = 'Pragmatic.Endpoints.Benchmarks.Authorization.ScopeResolutionBenchmarks.Scopes_Blocking_ConcurrentRequests';
  const direct = 'Pragmatic.Endpoints.Benchmarks.Authorization.ScopeResolutionBenchmarks.Scopes_Direct_ConcurrentRequests';
  const baseline = { [blocking]: 134_859, [direct]: 27_832 };

  assert.equal(compareAllocations({ [blocking]: 145_159, [direct]: 27_832 }, baseline).failed, false);
  assert.equal(compareAllocations({ [blocking]: 134_859 * 1.08 + 1, [direct]: 27_832 }, baseline).failed, true);
  assert.equal(compareAllocations({ [blocking]: 134_859, [direct]: 27_832 + 24 * 4 }, baseline).failed, true);
});

// The host's row on canada.json, on the runner: 1,218 B over 16 operations, 1,156 to 1,165 over 32, 1,134
// to 1,139 over 64, the same code every time (#298). A fixed amount per measurement, divided by however
// many operations BenchmarkDotNet chose for that runner's speed.
test('a one-off allocation per measurement is allowed in proportion to the operations it was averaged over', () => {
  const host = 'Pragmatic.Endpoints.Benchmarks.ResponseSerializationBenchmarks_Canada.Root_.Host_Reflection';
  const plain = 'A.B.SameNumbers';
  const baseline = { [host]: 1134 };

  assert.equal(compareAllocations({ [host]: 1218 }, baseline, null, null, { [host]: 16 }).failed, false);
  assert.equal(compareAllocations({ [host]: 1165 }, baseline, null, null, { [host]: 32 }).failed, false);
  assert.equal(compareAllocations({ [host]: 1134 + 24 }, baseline, null, null, { [host]: 1024 }).failed, true);
  assert.equal(compareAllocations({ [plain]: 1218 }, { [plain]: 1134 }, null, null, { [plain]: 16 }).failed, true);
});

// The constant search compiles a new query into EF Core's cache on every operation, so its bytes measure
// the cache: 113,875 to 114,623 B on the runner (#298), then 115,033, and a spread of 1.47% over six local
// launches (#1016). It is kept for its time and not judged on its allocations, with or without a baseline.
test('a row whose bytes measure EF Core\'s cache is not judged on its allocations', () => {
  const constant = 'Pragmatic.Persistence.Benchmarks.GridFilterBenchmarks.Search_ValueAsConstant';

  const result = compareAllocations({ [constant]: 200_000, 'A.B.Log': 2368 }, { 'A.B.Log': 2368 });

  assert.equal(result.failed, false);
  assert.deepEqual(result.unbaselined, []);
  assert.equal(compareAllocations({ [constant]: 200_000 }, { [constant]: 113_810 }).failed, false);
});

// The adapter's search, ten samples on the runner (#1016): 48,129 to 48,137 B in nine, 48,441 in one, over
// 4,096 operations with the row's own code the same. Six local launches measured it identical to the byte.
// 312 B over 4,096 operations is about 1.27 MB in one measurement, made somewhere else in the process.
test('the adapter search may take one measurement\'s foreign allocation over its operations, and no more', () => {
  const adapter = 'Pragmatic.Persistence.Benchmarks.GridFilterBenchmarks.Search_PrimeNGAdapter';
  const baseline = { [adapter]: 48_129 };

  assert.equal(compareAllocations({ [adapter]: 48_441 }, baseline, null, null, { [adapter]: 4096 }).failed, false);
  assert.equal(compareAllocations({ [adapter]: 48_442 }, baseline, null, null, { [adapter]: 4096 }).failed, true);
  assert.equal(compareAllocations({ [adapter]: 48_441 }, baseline, null, null, { [adapter]: 262_144 }).failed, true);
});

// Ten samples of the imaging rows on the runner, five runs at one commit (#1011): one measured 12,335 B more
// on the native pipeline, once, over 5 operations, while the other nine were 20,096 to the byte; before
// that, on BenchmarkDotNet 0.14.0, 18,876 B landed on the native contrast over 13 operations. Another
// thread's allocations, counted by a process-wide counter, on rows that measure few operations. Those native
// rows went with the native library (#991); the managed rows beside them carry the same allowance.
test('an allocation from another thread during a slow imaging row is allowed over its operations, and no more', () => {
  const pipeline = 'Pragmatic.Imaging.Benchmarks.UploadPathBenchmarks.Pipeline_Managed';
  const contrast = 'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Contrast_Managed';
  const blur = 'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Blur_Managed';
  const baseline = { [pipeline]: 20_096, [contrast]: 0, [blur]: 104 };
  const judge = (measured, operations) => {
    const own = Object.fromEntries(Object.keys(measured).map((name) => [name, baseline[name]]));
    return compareAllocations(measured, own, null, null, operations).failed;
  };

  assert.equal(judge({ [pipeline]: 22_563 }, { [pipeline]: 5 }), false);
  assert.equal(judge({ [contrast]: 1452 }, { [contrast]: 13 }), false);
  assert.equal(judge({ [contrast]: Math.ceil(18_876 / 13) + 1 }, { [contrast]: 13 }), true);
  assert.equal(judge({ [blur]: 104 + 24 }, { [blur]: 2048 }), true);
});

test('a benchmark with no baseline fails, so a new one arrives with its baseline', () => {
  const result = compareAllocations({ 'A.B.New': 100 }, {});

  assert.equal(result.failed, true);
  assert.deepEqual(result.unbaselined, [{ name: 'A.B.New', bytes: 100 }]);
});

test('allocating less passes and asks for the baseline to come down', () => {
  const result = compareAllocations({ 'A.B.Log': 2000 }, { 'A.B.Log': 2368 });

  assert.equal(result.failed, false);
  assert.deepEqual(result.improvements, [{ name: 'A.B.Log', bytes: 2000, base: 2368 }]);
});

// BenchmarkDotNet exits 0 when it cannot build a benchmark (seen on the first run of the workflow, #55):
// a benchmark that failed to run is only visible as one missing from the measurements.
test('a baselined benchmark that did not run fails, so a broken benchmark cannot pass by measuring nothing', () => {
  const result = compareAllocations({ 'A.B.Log': 2368 }, { 'A.B.Log': 2368, 'A.B.Gone': 10 });

  assert.equal(result.failed, true);
  assert.deepEqual(result.missing, [{ name: 'A.B.Gone', base: 10 }]);
});

// A pull request runs only the classes its change reaches (#172): the baseline of the others is not
// missing, nothing was asked of it.
test('on a partial run only the classes that ran are judged against the baseline', () => {
  const baseline = { 'A.B.Log': 2368, 'A.B.Gone': 10, 'A.Other.Write': 50 };

  const result = compareAllocations({ 'A.B.Log': 2368 }, baseline, ['A.B']);

  assert.deepEqual(result.missing, [{ name: 'A.B.Gone', base: 10 }]);
  assert.equal(result.failed, true);
  assert.equal(compareAllocations({ 'A.B.Log': 2368, 'A.B.Gone': 10 }, baseline, ['A.B']).failed, false);
});

// A new class has no baseline entry to go missing from: if it builds nothing, only this sees it.
test('on a partial run a selected class that measured nothing fails', () => {
  const result = compareAllocations({ 'A.B.Log': 2368 }, { 'A.B.Log': 2368 }, ['A.B', 'A.New']);

  assert.equal(result.failed, true);
  assert.deepEqual(result.notRun, [{ name: 'A.New' }]);
});

// BenchmarkDotNet skips a class whose [GlobalSetup] throws and exits 0; a class that never ran has no
// baseline entry to go missing from. RedactionOverheadBenchmarks went unmeasured every night that way (#183).
test('on a full run a listed class that measured nothing fails and is named, and the baseline is still judged whole', () => {
  const baseline = { 'A.B.Log': 2368, 'A.Other.Write': 50, 'A.Gone.Write': 10 };

  const result = compareAllocations({ 'A.B.Log': 2368, 'A.Other.Write': 50 }, baseline, null, ['A.B', 'A.Other', 'A.Skipped']);

  assert.equal(result.failed, true);
  assert.deepEqual(result.notRun, [{ name: 'A.Skipped' }]);
  assert.deepEqual(result.missing, [{ name: 'A.Gone.Write', base: 10 }]);
  assert.match(allocationReport(result, 2), /listed class\(es\) measured nothing[\s\S]*`A\.Skipped`/);
});

test('on a full run every listed class that ran within its baseline passes', () => {
  const baseline = { 'A.B.Log': 2368, 'A.Other.Write': 50 };

  assert.equal(compareAllocations({ 'A.B.Log': 2368, 'A.Other.Write': 50 }, baseline, null, ['A.B', 'A.Other']).failed, false);
});

test('allocations are read from the JSON reports, the larger of two jobs kept', () => {
  const dir = mkdtempSync(join(tmpdir(), 'bench-json-'));
  mkdirSync(join(dir, 'results'));
  const report = {
    Benchmarks: [
      { FullName: 'A.B.Log', Memory: { BytesAllocatedPerOperation: 100 } },
      { FullName: 'A.B.Log', Memory: { BytesAllocatedPerOperation: 120 } },
      { FullName: 'A.B.NoMemory' },
    ],
  };
  writeFileSync(join(dir, 'results', 'A.B-report-full-compressed.json'), JSON.stringify(report));

  assert.deepEqual(allocationsFromJson(dir), { 'A.B.Log': 120 });
});

test('the operations each allocation was averaged over are read with it, from the job whose figure is kept', () => {
  const dir = mkdtempSync(join(tmpdir(), 'bench-ops-'));
  const report = {
    Benchmarks: [
      { FullName: 'A.B.Log', Memory: { BytesAllocatedPerOperation: 120, TotalOperations: 16 } },
      { FullName: 'A.B.Log', Memory: { BytesAllocatedPerOperation: 100, TotalOperations: 64 } },
    ],
  };
  writeFileSync(join(dir, 'A.B-report-full-compressed.json'), JSON.stringify(report));

  assert.deepEqual(operationsFromJson(dir), { 'A.B.Log': 16 });
});

// ResponseSerializationBenchmarks<T> runs over three documents whose type is called Root; FullName says
// `<Root>` for all three, and the ratchet watched the largest of them only (#55).
test('a generic benchmark over two types of one name is kept apart by its report', () => {
  const dir = mkdtempSync(join(tmpdir(), 'bench-generic-'));
  const entry = (bytes) => ({
    Namespace: 'A',
    Type: 'B<Root>',
    FullName: 'A.B<Root>.Write',
    Memory: { BytesAllocatedPerOperation: bytes },
  });
  writeFileSync(join(dir, 'A.B_Twitter.Root_-report-full-compressed.json'), JSON.stringify({ Benchmarks: [entry(100)] }));
  writeFileSync(join(dir, 'A.B_Canada.Root_-report-full-compressed.json'), JSON.stringify({ Benchmarks: [entry(900)] }));

  assert.deepEqual(allocationsFromJson(dir), { 'A.B_Canada.Root_.Write': 900, 'A.B_Twitter.Root_.Write': 100 });
});

test('BenchmarkDotNet time cells are read in nanoseconds', () => {
  assert.equal(parseTime('559.2 μs'), 559_200);
  assert.equal(parseTime('1,093.9 μs'), 1_093_900);
  assert.equal(parseTime('10.595 ms'), 10_595_000);
  assert.equal(parseTime('62.86 ns'), 62.86);
  assert.equal(parseTime('NA'), null);
});

test('a CSV row keeps its parameters, so two rows of one method stay apart', () => {
  const csv = [
    'Method;Job;IterationCount;Size;Mean;Error',
    'Write;DefaultJob;Default;10;1.5 μs;0.1 μs',
    'Write;DefaultJob;Default;100;12.0 μs;0.4 μs',
  ].join('\n');

  assert.deepEqual(rowsFromCsv(csv), [
    { method: 'Write(Size=10)', job: 'DefaultJob', meanNs: 1500 },
    { method: 'Write(Size=100)', job: 'DefaultJob', meanNs: 12000 },
  ]);
});

// The separator is the culture's list separator: ';' on an Italian Windows, ',' on the Linux runner,
// where a mean with a thousands separator is quoted. The first run on the runner paired nothing (#55).
test('a comma-separated CSV with quoted cells is read as the runner writes it', () => {
  const csv = [
    'Method,Job,Mean,Error,Allocated',
    'Serilog_Production,DefaultJob,"1,151.8 ns",12.94 ns,3000 B',
    'Serilog_Simple,DefaultJob,312.5 ns,1.02 ns,528 B',
  ].join('\n');

  assert.deepEqual(rowsFromCsv(csv), [
    { method: 'Serilog_Production', job: 'DefaultJob', meanNs: 1151.8 },
    { method: 'Serilog_Simple', job: 'DefaultJob', meanNs: 312.5 },
  ]);
});

// The Result benchmarks measure 0.0000 ns on the runner: below the timer, so their ratio is NaN or
// Infinity, and one of them made the geometric mean of 80 benchmarks NaN (#55).
test('a time below a nanosecond is listed apart and kept out of the ratios', () => {
  const report = abReport(
    { 'R | Empty | DefaultJob': 0, 'R | Log | DefaultJob': 200 },
    { 'R | Empty | DefaultJob': 0.0097, 'R | Log | DefaultJob': 150 },
  );

  assert.match(report, /Geometric mean of the ratios over 1 benchmark\(s\): \*\*0\.750\*\*/);
  assert.match(report, /1 benchmark\(s\) under 1 ns on a side, too fast to compare: `R \| Empty \| DefaultJob`/);
  assert.doesNotMatch(report, /NaN|Infinity/);
});

test('the A/B report pairs a benchmark with itself across the two sides', () => {
  const write = (root, mean) => {
    mkdirSync(join(root, 'results'), { recursive: true });
    writeFileSync(join(root, 'results', 'A.B-report.csv'), `Method;Job;Mean\nLog;DefaultJob;${mean}\n`);
  };
  const base = mkdtempSync(join(tmpdir(), 'bench-base-'));
  const head = mkdtempSync(join(tmpdir(), 'bench-head-'));
  write(base, '200.0 ns');
  write(head, '150.0 ns');

  const report = abReport(timesFromCsv(base), timesFromCsv(head));

  assert.match(report, /\| A\.B \| Log \| DefaultJob \| 200\.0 ns \| 150\.0 ns \| 0\.75 \|/);
  assert.match(report, /Geometric mean of the ratios over 1 benchmark\(s\): \*\*0\.750\*\*/);
});

/**
 * A pull request runs the head alone. The base side was built again by BenchmarkDotNet and run as long, for timings that never fail
 * the job, and doubled it: #1191 and #1192 waited two hours on it. The ratchet reads only the head.
 */
test('a pull request runs every suite on the head alone', () => {
  SUITES.forEach((_, i) => assert.deepEqual(sidesFor(i, { headOnly: true }), ['head']));
});

test('the control: the nightly and a run by hand run both sides, alternated suite by suite', () => {
  assert.deepEqual(sidesFor(0), ['base', 'head']);
  assert.deepEqual(sidesFor(1), ['head', 'base']);
  assert.deepEqual(sidesFor(2), ['base', 'head']);
});

test('with the head alone the summary says where the timings are, instead of an empty comparison', () => {
  const report = timingReport({ headOnly: true, headTimes: { 'A.B | Log | DefaultJob': 150 } });

  assert.match(report, /Not compared on a pull request/);
  assert.match(report, /`base` left at `main`/);
  assert.doesNotMatch(report, /No benchmark ran on both sides/);
});

test('the control: with both sides the summary is the A/B', () => {
  const report = timingReport({ baseTimes: { 'A.B | Log | DefaultJob': 200 }, headTimes: { 'A.B | Log | DefaultJob': 150 } });

  assert.match(report, /Geometric mean of the ratios over 1 benchmark\(s\): \*\*0\.750\*\*/);
});

/**
 * ⚠️ BenchmarkDotNet builds its own copy of a suite, the whole graph and the generator included, and kills the build at 120 s by default.
 * Endpoints and Persistence go past that on the runner: ten classes measured nothing on every pull request that changed the generator
 * (#514). Every suite, on both sides of the A/B, gets the longer timeout, since the head's script builds the arguments for both.
 */
test('every suite builds with the long timeout, whatever it filters', () => {
  for (const suite of SUITES) {
    for (const filters of [['*'], ['*Grid*', '*Save*']]) {
      const args = suiteArgs(suite, filters);
      const at = args.indexOf('--buildTimeout');
      assert.ok(at >= 0, `${suite.name} passes --buildTimeout`);
      assert.equal(args[at + 1], String(BUILD_TIMEOUT_SECONDS), suite.name);
    }
  }

  assert.equal(BUILD_TIMEOUT_SECONDS, 900, 'the owner\'s figure (#514): past 120 s, with room for the runner');
});

/**
 * A pull request's run takes fewer iterations than BenchmarkDotNet's default job: a run of the classes a JPEG change reached took
 * 36 minutes a side (#1090). The counts are options, not `--job short`: an option changes the job a class declares, where `--job`
 * adds a second one beside it and runs those classes twice. The nightly run keeps the default job.
 */
test('a pull request runs every suite with the short counts, and the nightly run with the default job', () => {
  for (const suite of SUITES) {
    const short = suiteArgs(suite, ['*'], { short: true });
    for (const [option, value] of Object.entries(PULL_REQUEST_COUNTS)) {
      const at = short.indexOf(option);
      assert.ok(at >= 0, `${suite.name} passes ${option}`);
      assert.equal(short[at + 1], String(value), `${suite.name} ${option}`);
    }
    assert.ok(!short.includes('--job'), `${suite.name} does not add a job`);

    const full = suiteArgs(suite, ['*']);
    for (const option of Object.keys(PULL_REQUEST_COUNTS)) assert.ok(!full.includes(option), `${suite.name} nightly has no ${option}`);
  }

  assert.deepEqual(PULL_REQUEST_COUNTS, { '--launchCount': 1, '--warmupCount': 3, '--iterationCount': 5 });
});

/**
 * ⚠️ BenchmarkDotNet 0.14.0 does not know .NET 10: it classes it `NotRecognized`, which sorts before .NET Core 2.0, and applies that
 * runtime's workaround, which reports 0 for every measured iteration allocating 8 KB or less. `Blur_Managed` allocated 1,592 B over 11
 * operations and was reported as 0 (#1012). A report from a BenchmarkDotNet that does not know the runtime it ran on is refused.
 */
test('a report from a BenchmarkDotNet that does not know its runtime fails the ratchet', () => {
  const report = (bdn, runtime) => {
    const dir = mkdtempSync(join(tmpdir(), 'bench-runtime-'));
    writeFileSync(join(dir, 'A.B-report-full-compressed.json'), JSON.stringify({
      HostEnvironmentInfo: { BenchmarkDotNetVersion: bdn, RuntimeVersion: runtime },
      Benchmarks: [{ FullName: 'A.B.Log', Memory: { BytesAllocatedPerOperation: 0, TotalOperations: 11 } }],
    }));
    return dir;
  };

  assert.deepEqual(blindReports(report('0.14.0', '.NET 10.0.15 (10.0.1526.53008)')), [
    { report: 'A.B', benchmarkDotNet: '0.14.0', runtime: '.NET 10.0.15 (10.0.1526.53008)' },
  ]);
  assert.deepEqual(blindReports(report('0.14.0', '.NET 9.0.4 (9.0.425.16305)')), []);
  assert.deepEqual(blindReports(report(KNOWN_BENCHMARKDOTNET, '.NET 10.0.15 (10.0.1526.53008)')), []);
  assert.equal(blindReports(report(KNOWN_BENCHMARKDOTNET, '.NET 11.0.0 (11.0.25.1)')).length, 1, 'a runtime newer than the table says');
  assert.equal(blindReports(report('9.9.9', '.NET 10.0.15 (10.0.1526.53008)')).length, 1, 'a version nobody checked');
  assert.equal(blindReports(report(undefined, undefined)).length, 1, 'a report that does not say');

  const result = compareAllocations({ 'A.B.Log': 0 }, { 'A.B.Log': 0 }, null, null, {}, [{ report: 'A.B', benchmarkDotNet: '0.14.0', runtime: '.NET 10.0.15' }]);
  assert.equal(result.failed, true);
  assert.match(allocationReport(result, 1), /does not know the runtime/);
});

test('the suites are on a BenchmarkDotNet that knows the runtime they run on', () => {
  const props = readFileSync(new URL('../Directory.Packages.props', import.meta.url), 'utf8');
  const version = /Include="BenchmarkDotNet" Version="([^"]+)"/.exec(props)?.[1];

  assert.equal(version, KNOWN_BENCHMARKDOTNET);
});

/**
 * A full run on a pull request failed three times on #1156, each time on a different row the change did not touch, with the code the
 * same on both sides (#1157). A row that fails is measured once more in the same job: a one-off excursion does not repeat on the same
 * row, a real regression allocates the same again.
 */
const judge = (operations = {}) => (name, base) => toleranceFor(base, name, operations[name]);

test('a row that fails the ratchet once and passes when measured again does not fail the run', () => {
  const first = compareAllocations({ 'A.B.Log': 2368 + 96, 'A.B.Write': 50 }, { 'A.B.Log': 2368, 'A.B.Write': 50 });
  assert.equal(first.failed, true);

  const result = confirmOnRemeasure(first, { 'A.B.Log': 2368 }, judge());

  assert.equal(result.failed, false);
  assert.deepEqual(result.regressions, []);
  assert.deepEqual(result.cleared, [{ name: 'A.B.Log', bytes: 2464, base: 2368, again: 2368 }]);
});

test('a row that fails the ratchet on both measurements fails the run, and the report shows both figures', () => {
  const first = compareAllocations({ 'A.B.Log': 2368 + 24 }, { 'A.B.Log': 2368 });

  const result = confirmOnRemeasure(first, { 'A.B.Log': 2368 + 24 }, judge());

  assert.equal(result.failed, true);
  assert.deepEqual(result.regressions, [{ name: 'A.B.Log', bytes: 2392, base: 2368, again: 2392 }]);
  assert.deepEqual(result.cleared, []);
  assert.match(allocationReport(result, 1), /\| `A\.B\.Log` \| 2368 B \| 2392 B \| 2392 B \|/);
});

test('the second measurement is judged with its own operations', () => {
  const row = 'Pragmatic.Imaging.Benchmarks.OperationBenchmarks.Blur_Managed';
  const first = compareAllocations({ [row]: 104 + 12_336 / 6 }, { [row]: 104 }, null, null, { [row]: 1024 });
  assert.equal(first.failed, true);

  assert.equal(confirmOnRemeasure(first, { [row]: 104 + 12_336 / 6 }, judge({ [row]: 6 })).failed, false, 'over six operations the one-off allowance covers it');
  assert.equal(confirmOnRemeasure(first, { [row]: 104 + 12_336 / 6 }, judge({ [row]: 1024 })).failed, true, 'over 1,024 it does not');
});

test('a row the second measurement did not reach still fails', () => {
  const first = compareAllocations({ 'A.B.Log': 2464 }, { 'A.B.Log': 2368 });

  const result = confirmOnRemeasure(first, {}, judge());

  assert.equal(result.failed, true);
  assert.deepEqual(result.regressions, [{ name: 'A.B.Log', bytes: 2464, base: 2368, again: undefined }]);
  assert.match(allocationReport(result, 1), /\| `A\.B\.Log` \| 2368 B \| 2464 B \| — \|/);
});

test('a row cleared by the second measurement does not clear the run\'s other failures', () => {
  const first = compareAllocations({ 'A.B.Log': 2464, 'A.B.New': 10 }, { 'A.B.Log': 2368 });

  const result = confirmOnRemeasure(first, { 'A.B.Log': 2368 }, judge());

  assert.equal(result.failed, true);
  assert.deepEqual(result.unbaselined, [{ name: 'A.B.New', bytes: 10 }]);
  assert.match(allocationReport(result, 2), /Failed once, passed when measured again/);
});

test('a failing row is measured again by its method alone, in its own class, generic or not', () => {
  assert.deepEqual(remeasureFilters(['A.B.Log'], ['A.B', 'A.C']), ['A.B.Log', 'A.B<*>.Log']);
  assert.deepEqual(
    remeasureFilters(['A.Response_Twitter.Root_.Host_Reflection', 'A.Response_Canada.Root_.Host_Reflection'], ['A.Response']),
    ['A.Response.Host_Reflection', 'A.Response<*>.Host_Reflection'],
    'a generic class runs the method for every type argument, and once',
  );
  assert.deepEqual(remeasureFilters(['A.B.Resize(Scale: 0.5)'], ['A.B']), ['A.B.Resize', 'A.B<*>.Resize'], 'parameters are not part of the filter');
  assert.deepEqual(remeasureFilters(['A.BC.Log'], ['A.B', 'A.BC']), ['A.BC.Log', 'A.BC<*>.Log'], 'the class whose name the row continues');
});

test('every imaging operation row in the baseline takes the one-off allowance, a new one included', () => {
  const baseline = JSON.parse(readFileSync(new URL('../benchmarks/allocation-baseline.json', import.meta.url), 'utf8'));
  const operations = Object.keys(baseline).filter(name => name.startsWith('Pragmatic.Imaging.Benchmarks.OperationBenchmarks.'));

  assert.ok(operations.length > 0, 'the baseline lists no imaging operation row');
  assert.deepEqual(operations.filter(name => !(name in ONE_OFF_BYTES)), []);
});
