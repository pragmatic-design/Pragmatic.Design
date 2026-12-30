# Testing: how to get a green light that means something

The gate is **one script**, `scripts/check.mjs`, and CI runs exactly it. Anything else (a bare
`dotnet build`, a bare `dotnet test` over the solution) can report success on a repository that does
not build and whose tests do not pass. That is not hypothetical; it happened, and this page exists so
it does not happen again.

## Commands

```bash
node scripts/check.mjs --tier fast     # dev loop: build + hermetic tests of changed modules
node scripts/check.mjs --tier full     # clean build --warnaserror + ALL hermetic suites
node scripts/check.mjs --tier build    # the full tier without its hermetic suites: CI's build job
node scripts/check.mjs --tier hermetic --shard 2/3   # one CI job's part of the hermetic suites (scripts/hermetic-shards.mjs)
node scripts/check.mjs --tier aot      # publish the AOT smokes Native AOT and run them
node scripts/check.mjs --tier docker   # the container suites, one at a time
node scripts/check.mjs --tier docker --shard 2/3   # one CI job's part of them (scripts/docker-shards.mjs)
node scripts/check.mjs --tier all      # full, then aot, then docker  ← before a commit series or a publish
node scripts/check.mjs --tier docs     # the full tier's source-only checks: no build, no suites (~1 min)
node scripts/check.mjs --tier verify   # only: does every path CI names exist?
```

`--tier docs` is what CI runs for a pull request that changes only Markdown nothing builds:
`scripts/ci-paths.mjs` classifies the changed paths, and on `docs` the build job runs this tier while the
hermetic and container shards and Pack & Validate skip their work. A module's `README.md` and `docs/`, the root
`README.md` (all packed into packages) and anything under `marketplace/` (skills, synced from compiled
examples) still run everything. It is not a gate for code: it leaves out the build and whatever reads it.

Options: `--jobs N` (hermetic parallelism, default cores−2), `--keep-going` (don't stop at the first
red suite), `--only <substring>` (run only the suites whose name contains it; **narrows the suites and
nothing else**: the clean build and every ratchet still run, and the run declares itself NOT the gate,
at the top and again at the end), `--shard k/n` (with `--tier docker`: the `k`-th of the `n` parts
of the container suites in `scripts/docker-shards.mjs`; with `--tier hermetic`: the `k`-th of the parts
`scripts/hermetic-shards.mjs` computes from the hermetic suites on disk; unlike `--only` it is the gate
for its part, because the union of the shards is every suite).

## Which tier, when

Measured on one `--tier all` run late in a working session (see the note on drift below), and the
reason there are two answers rather than one:

| tier | | |
|---|---|---|
| `--tier full` | **4m 04s** | **13 961** tests (0 skipped), 107 hermetic suites: the clean build, every hermetic suite, the samples, and the rest (ratchets, SBOM, vulnerability scan) |
| `--tier aot` | **1m 08s** | three Native AOT publishes |
| `--tier docker` | **16m 54s** inside `all` | **20** suites, **3 003** tests (0 skipped): TimeOff 4m 29s, Showcase 3m 25s, Casework 2m 53s, Warehouse 1m 32s, Mapping.EFCore 49s, Messaging 45s, Migrations 30s, Conformance 30s, Invoicing 27s, Privacy.E2E 20s, Persistence.EFCore 17s, the rest under 10s each |

The whole `--tier all` is **~22 min** on that run. The docker tier is about half a minute cheaper inside
`all` than standalone, where it pays its own clean build. Migrations is split across the two: its
hermetic tests live in `Pragmatic.Migrations.Core.Tests` (full tier), and `Pragmatic.Migrations.Tests`
holds the 74 that need a container.

⚠️ **Counts are trustworthy; timings are not, and the easy explanation is wrong.** Three `--tier all`
runs on the **same commit** gave docker **11m 56s → 14m 05s → 14m 33s**, full **2m 17s → 2m 35s →
3m 07s**, aot **57s → 1m 01s → 1m 23s**. Remeasured with nothing else running, it came out **slower
still**, so a busy machine does not explain it.

What settles it is the build: **583 warnings, identical** (the very same work) in **59.5s → 1m 08s →
1m 38s**. The machine drifts over a session, and stopping one's own commands does not undo it. So the
table's timings are an upper bound rather than a baseline: a late run is not comparable with a morning
one, and a delta is read between two consecutive runs rather than against this table.

**Per story: `--tier full`.** It keeps the half no suite can see (the clean build with
`--warnaserror`, and every ratchet) plus every hermetic test, which is what catches a source
generator regression.

⚠️ **What it does not cover is the container suites.** A story whose new test lives in one of them
(`Showcase.IntegrationTests`, `Invoicing.IntegrationTests`, …) has to run it:
`--tier docker --only <Suite>`. Invoicing alone is ~27s against ~17 min for the whole tier.

**Per batch: `--tier all`**, before a publish or a series of commits. Paying the whole thing for every single
story is what makes people abandon the gate for a bare `dotnet test`, which is the incremental-build
trap this script exists to close.

CI splits it further. `ci.yml` runs `--tier build` (the clean build, every ratchet, the supply chain
and the samples) beside three `--tier hermetic --shard k/3` jobs and three `--tier docker --shard k/3`
jobs, all at once; the job named `Gate (clean build + hermetic tests)`, the check the branch rules
require, is green when the build and the three hermetic shards are. The hermetic suites ran inside the
gate job until the job took 22 to 39 minutes against its limit of 40: 15 to 20 minutes of suites, two at
a time on the runner's four cores, after 9 to 11 of build. Each hermetic shard builds only its own suites
and what they reference, and the split is computed from the suites on disk, longest first, from the
runner's durations in `scripts/hermetic-shards.mjs`, so a new suite runs in one of them without being
placed.

The container suites stay one at a time **within** a job, and their jobs run on separate runners, which
do not share a Docker. The shards are an explicit map in `scripts/docker-shards.mjs`, balanced by each
suite's duration on the CI runner, and the full tier fails when a container suite is in no shard or a
shard names one that does not exist: a suite added with `<RequiresDocker>` has to be placed, or no CI job
would run it. Before the split, one container job ran ~28 minutes after a gate of 10–17, 38–45 minutes
per pull request.

⚠️ **Where the container tier's time goes is not where it looks.** Dividing a suite's wall clock by
its test count measures the scaffolding, not the tests: Migrations averages "445 ms per test" while its
358 tests execute in **15.7s**, 9% of the suite. The rest is whatever expensive resource is built once
per test: held as a field on the test class with `IAsyncLifetime`, which xUnit instantiates per test
method. A **container** held that way is started per test; Showcase's `IntegrationTestBase` holding a
whole **ASP.NET host** that way means building and disposing it 585 times at ~446 ms each. Sharing
them per class and per collection halves the tier (**10m 51s to 5m 28s**, same suites, same counts).

⚠️ **Two things keep `--tier full` short.** The smaller: the SBOM and the vulnerability scan answer
*unchanged* against a dependency graph that has not moved, so read the row as a **warm** repeat run,
and expect minutes more on the first run after a dependency change. The larger: the hermetic suites
run in parallel, so the tier's total is their makespan, not their **sum**: a run whose column sums to
755s finishes its suite phase in 40s.

⚠️ **A standalone `--tier docker` and the docker phase of `--tier all` are different runs**: `all`
reaches the container suites with the solution already built and the machine already warm. The
standalone tier prints its own `docker: <elapsed>` line so the two are not confused.

⚠️ **`--jobs` parallelises the hermetic tier and the container tier stays sequential**, and the
two are separate decisions. The runner yields (`scripts/lib/spawn-async.mjs`, tested in
`scripts/spawn-async.test.mjs`): with a synchronous `spawnSync` the worker pool's `async` workers would
never overlap, every tier total would be a sum, and the container tier's sequential-ness would come from
that defect rather than from its `parallel: false`. The container tier is sequential **on purpose**:
see the pruning note below.

### One run at a time

⚠️ **Two gate runs cannot overlap**, and the second is refused instead of allowed to try. Everything builds into a single `artifacts/build`, so a clean build in one run deletes what the
other is compiling: measured, a `--tier docker` started beside a `--tier full` failed with
*build --warnaserror … FAIL (390 error markers)*: wreckage shaped exactly like a code failure. The
refusal names the holder and how long it has held. A run killed with Ctrl-C leaves the lock behind; it
goes stale after 45 minutes rather than wedging the next run. `--tier verify` is exempt.

⚠️ A bare `dotnet test` beside a gate is a different matter: it writes elsewhere, so it does not
corrupt the build, but it competes for CPU and can leave test hosts behind. The gate sweeps orphaned
hosts at startup; it cannot sweep what is still running.

### Running the container suites in parallel: `--docker-jobs N`

Measured on a tier of **13 suites**, without the application examples, so the absolute numbers below
belong to that smaller tier and the ratio is what holds:

| | | |
|---|---|---|
| `--docker-jobs 1` (default) | **5m 32s** | one at a time, pruning between every suite |
| `--docker-jobs 2` | **4m 11s–4m 14s**, five consecutive green runs | −23%, 2421 passed each time |
| `--docker-jobs 3` | **4m 17s** | no better than 2 |

**The default stays 1**, and the knob is there so the choice is a flag rather than an argument. Three
is not better than two because the suites run in **waves**: a wave cannot start until the previous one
drains, since pruning stopped containers and unused volumes is what keeps the daemon healthy across a
long tier and it cannot run beside a suite that is starting one: an unused volume is also a volume
nobody has attached *yet*. `Showcase.IntegrationTests` at 1m47 is alone on its wave's critical path,
so widening the wave adds idle workers, not throughput.

⚠️ The lever that would matter is **ordering**, not width: start the long suites first and let the
short ones fill in around them, and the floor is Showcase plus a tail rather than a sum of wave
maxima. That needs either an open pool (which gives up the prune cadence, and the daemon degrading
after about seven suites is exactly what that cadence exists to prevent) or durations remembered
between runs. Neither is done.

⚠️ **Shared does not mean shared all the way down.** The container is per class and the **database is
per test**, because the migration scenarios diff a desired schema against the real database and a
neighbour's tables would enter that diff. The host is per collection and the **DI root** comes with
it, so singletons now live for the run: a class that needs cold ones overrides
`IntegrationTestBase.NeedsItsOwnHost` and says why.

**To find the next one**: run the suite with `-v n`, sum the `[N ms]` column, and subtract it from the
wall clock. What is left is the scaffolding.

## Three ratchets on the AOT surface

`--tier full` runs all three, after the clean build:

**`generated code serializes without reflection`** reads every `.g.cs` in the build output and fails on
an untyped `ReadFromJsonAsync<T>` or `Deserialize<T>`. Such a call site is invisible at run time,
because a reflection fallback answers for it.

**`trim/AOT warnings from Pragmatic assemblies`** counts IL2026/IL3050 attributable to `Pragmatic.*`
projects against a budget that may fall and never rise. It is not zero and will not be: EF Core is out
of scope, assembly scanning is incompatible with trimming by construction, and a logging provider that
renders arbitrary objects is reflective by definition. What it prevents is a new untyped serializer
call, or a new endpoint mapped with a handler `Delegate`, arriving unnoticed.

**`reflection in runtime source`** counts reflection calls in the `src/` of every runtime module
(tests, generators, analyzers and `Migrations.Cli` excluded) against a second budget,
`REFLECTION_BUDGET`.

It exists because the trim ratchet above provably cannot see most of the reflection in this repo.
IL2026/IL3050 measure trim-safety as the linker sees it, and `GetProperty` on a type the caller already
named, `GetCustomAttribute` and `GetInterfaces` produce no warning at all: a module can report **zero**
trim warnings and still contain reflection. Two different properties, and each needs its own gate.

It is source-level and deliberately crude: it counts call sites, not reachability. A site that is
annotated and unreachable by default counts the same. Lowering it means deleting the call.

A member lookup counts only when the line also carries `BindingFlags` or a `typeof(...)`, and comments
and string literals are stripped first. Without that the count is inflated by comments that name an API to say it is *not* used, by our own `LogContext.GetProperty`, and by EF Core's
`entityType.GetProperties()`, none of which is reflection.

Lower either budget when its count comes down. Never raise one to make a build pass: that turns the
signal that measures the trend into a record of having given up on it.

## The ratchet on what a package declares about its own contracts

**`a contract a package registers says who registers it`** runs before the build. It counts the
interfaces this repository declares that a Pragmatic package registers (`services.AddScoped<IFoo,
Foo>()` and its variants, anywhere in a `src` tree) and whose own file carries no `[ProvidedByHost]`.
102 at the initial measurement, of 117 registered.

It exists because that attribute is what tells a module's generator who registers a contract, and
**nothing failed when a package forgot it**: the build here stayed green and the failure landed on the
first application that injected the contract from a `[Service]`, as PRAG1641 on code that is correct.
Four contracts were in exactly that state when the mechanism was finished: `IFileStorage`,
`IEmailSender`, `ITenantStore` and `IStringLocalizer`.

⚠️ It is a population to triage, not a bug list: a contract only the framework resolves is registered
the same way and counted the same. What makes a reported one real is whether an application's own
`[Service]` would ever take it in its constructor. And it reads by **name**, so what it can say about
a name two packages declare is nothing; those are dropped rather than guessed at.

## The ratchet on attributes nothing reads

**`attributes nothing reads`** counts the public attribute types the framework declares that nothing
reads except a check on how they are written, and, for the types something *does* read, the settable
properties nothing names. **3 and 0** at the initial measurement, of 295 declared attributes.
`node scripts/attribute-readers.mjs` prints the names.

It exists because `[MessageMiddleware]` registered nothing. Its only reader was a shape diagnostic
verifying the class implements the interface, so a middleware declared that way compiled, passed its
own check, and the pipeline never called it, and there is **nothing to observe from outside**, because
the messages are still handled, just not wrapped. `ForMessageType` was the same defect one
level down: declared, documented, read by nobody, while the type around it was read, so a type-level
count reported it clean.

"Read" is evidence in the source rather than a list somebody keeps: the token `FooAttribute` outside
the file that declares it, or an index constant (`AttributeNames.Foo`) used somewhere, or an override
of an attribute base class the framework reads. Anything inside a `RegisterShapeDiagnostic(…)` call is
not a read, which is the whole shape being counted.

⚠️ **It does not catch a declaration that is read but never reaches what runs.**
`[FromBusinessTimezone]` was read the whole time (by the model binder at run time and by the Temporal
feature in the generator), and the defect was that the declaration never reached the generated
`{Trigger}Body` record, the type the endpoint deserializes. *Is it read* and *does it reach what runs*
are two questions; only the first is countable here. The second is what an example plus an assertion
answers, which is the coverage measure above.

⚠️ It undercounts on purpose: a token match says something *names* this, not that something *acts* on
it, so every attribute it reports is genuinely unread while some read-only-in-a-dead-branch are not
reported. And a property named like a common word (`Order`, `Name`) reads as read. Both are the cost
of not keeping an exclusion list. Five false readings were corrected out of the measure before its
number went into a budget, two of which read **low**; each is a case in
`scripts/attribute-readers.test.mjs`.

## The AOT tier

`--tier aot` publishes nine samples Native AOT and runs the binaries. It is the only signal that
answers *does this work when published*: a solution can compile clean with every test green while a
generated endpoint published AOT answers **500**, or **200 with an empty body**, which is worse,
because it looks like success. Left as manual smokes, that goes unnoticed.

It needs the native toolchain (Windows: a Visual Studio C++ workload; Linux: `clang` and `zlib1g-dev`). When it is missing
the tier **fails** rather than skipping: a skip that reads as a pass is the failure mode this tier exists to prevent. See
`examples/aot-smoke/README.md` for what each sample covers.

**Where it runs.** In CI, the `Native AOT smokes` job of `ci.yml`, on `ubuntu-latest`. It runs beside the gate on every pull
request and merge group whose scope is `full` (`scripts/ci-paths.mjs`), and on every push to `main`. `release.yml` runs `ci.yml`
before `pack`, so a `nuget-v*` tag cannot publish with a red smoke (#825). On Linux the gate runs the smoke scripts with `pwsh`,
on Windows with Windows PowerShell.

## Benchmarks

Performance is not in the gate. `.github/workflows/benchmarks.yml` runs the Logging, Result,
Endpoints, Documents, Persistence and Configuration benchmarks (`SUITES` in `scripts/benchmarks.mjs`) nightly, on
demand, and on a pull request that changes a benchmark, the harness,
a module's source, the shared code or a file every project is built with, through
`node scripts/benchmarks.mjs ci`. It judges two kinds of result differently:

- **Allocations fail the run.** Bytes allocated per operation are deterministic for a code path, so
  they hold on a shared runner. `benchmarks/allocation-baseline.json` holds one number per benchmark;
  a benchmark that allocates more than its baseline, has no baseline, or has a baseline and did not
  run turns the run red. "More" means beyond 16 bytes or 0.25% of the baseline, whichever is larger:
  the first is the averaging noise of a many-operation benchmark, the second the pooled-buffer
  growth of one that serialises a large document (up to 270 B on 483 KB over three runs).
  A benchmark whose allocations are not deterministic — one that blocks on a task under concurrent
  load, one that runs a query through EF Core — has its own share in
  `ROW_TOLERANCES` (`scripts/benchmarks.mjs`), stated beside the spread measured on the runner. One
  that allocates a fixed amount once per measurement, which BenchmarkDotNet divides by however many
  operations it chose for the runner's speed, has a bound in bytes in `ONE_OFF_BYTES`, allowed over the
  operations the row was measured on. The same table holds the slow imaging rows for another reason:
  BenchmarkDotNet counts the allocations of every thread in the process, so what another thread
  allocates during one of their measurements of a few operations moved a row by kilobytes (#1011). An
  allowance hides a regression smaller than itself, so what those rows allocate is pinned to the byte
  on the calling thread by a test in the gate (`TheBenchmarkedOperationsAllocateWhatTheyDidTests`).
  A row whose bytes measure something that is not Pragmatic code is listed in `ALLOCATIONS_NOT_JUDGED`:
  it runs for its time, has no baseline, and is not judged on what it allocates. The one there compiles a
  new query into EF Core's cache on every operation (#1016).
  The rule that a baselined benchmark must run matters because BenchmarkDotNet exits 0 when it cannot build a benchmark. One that
  allocates less asks for the baseline to come down.
  **A row that allocates more is measured a second time before the run fails** (`scripts/benchmark-remeasure.mjs`): only
  that row's method, on the head, in the same job and with the same counts. The run fails if the second figure is beyond
  the allowance too, or if the second run did not measure the row; the report shows both figures, and a row that passed
  the second time is listed apart. A real regression is a property of the code path and allocates the same twice. Three
  full runs on #1156 each failed on a different row the change did not touch, with the code the same on both sides
  (#1157): what moves those rows is not established, but it did not stay on one row. A row with no baseline, a baselined
  row that did not run and a class that measured nothing are not measured again: they fail as before.
  ⚠️ The figures are only as good as BenchmarkDotNet's reading of the runtime. A version that does not
  recognise the runtime it runs on treats it as older than .NET Core 2.0 and reports 0 for every
  measured iteration that allocates 8 KB or less: on 0.14.0, which stops at .NET 9, a row with a few
  operations per iteration could allocate on every call and still read 0, and jumped when something else
  in the process pushed it past 8 KB (#1012). `RUNTIMES_BY_BENCHMARKDOTNET` in `scripts/benchmarks.mjs`
  holds the newest .NET each version used here recognises, read in its source, and a report outside it
  fails the run. Moving the suites to a new .NET, or BenchmarkDotNet to a new version, means checking
  `CoreRuntime.FromVersion` of that version and adding it there.
- **Times never fail it.** A hosted runner varies by 10–20% from one run to the next, so times are
  not compared with a stored history: base and head run on the same VM, alternated suite by suite,
  and the job summary shows the ratio for each benchmark. That happens on the nightly run and on a run
  started by hand: for a branch, run the workflow on it with `base` left at `main`. **A pull request runs
  the head alone** (`--head-only`): the ratchet reads only the head, and the base side, built and run
  as long again, doubled the job for timings that never fail it.

A new or lowered baseline is copied from the run, never measured on a laptop: every run uploads
`allocation-baseline.proposed.json` with the reports. Allocations differ between operating systems,
and the baseline is the runner's.

**A pull request runs only the benchmark classes its change reaches** (`scripts/benchmark-selection.mjs`):
a class whose file changed, a class that uses a changed helper (through as many helpers as it takes),
and a class whose baseline entry changed. The helpers include the source of every module the benchmark
project references, transitively: a type changed under a module's `src/` runs the classes that use it.
A change to a project or lock file of the benchmark project or of a module it references runs that
whole suite, and so does a change to a generator it is built with, or to the shared code compiled into
every generator (`shared/SourceGen/`): what they change is generated code, which no benchmark names. A
change to the harness or to `Directory.Build.props`, `Directory.Build.targets`,
`Directory.Packages.props` or `global.json` runs everything. A change to a module no benchmark project
references runs nothing. The ratchet then judges only the classes that ran. It fails one that measured
nothing, which also catches a new class that cannot fail as missing from the baseline. The proposed
baseline is still the whole file.

**A pull request also runs fewer iterations** (`PULL_REQUEST_COUNTS` in `scripts/benchmarks.mjs`): one
launch, three warmups and five measured iterations, where the default job runs until its error is
small. The allocations come from the memory diagnoser's own pass, which the counts do not change. The
nightly run keeps the default job.
The counts are BenchmarkDotNet options, not `--job short`, which adds a second job beside the one a
class declares and runs that class twice.

**The nightly run measures every benchmark, and lists every class first.** A class the suites list
that measures nothing fails the run, named in the report: BenchmarkDotNet skips a class whose
`[GlobalSetup]` throws and still exits 0, and a class that never ran has no baseline entry to go
missing from (#183).

**The comparison with other imaging libraries runs on its own** (#990).
`Pragmatic.Imaging.Comparison.Benchmarks` times Pragmatic.Imaging, SkiaSharp, Magick.NET and NetVips on the stages
of `UploadPathBenchmarks`, each library through its own fastest path and on one thread. It is not in `SUITES`, so no
pull request runs it and the allocation ratchet never reads another library's allocations.
`.github/workflows/imaging-comparison.yml` runs it by hand on the runner:
1. Every library's every stage runs once and its output is checked: the sizes, a PNG round trip identical to the
   source, JPEGs an independent decoder reads. A wrong output stops the run before anything is timed.
2. BenchmarkDotNet times all the libraries in the same run, and the job summary shows the tables.

The report, with its date, goes under `Pragmatic.Imaging/benchmarks/reports/`; it is never a baseline.
`scripts/comparison-libraries.mjs` fails the gate if a shipped package depends on one of these libraries.

**The comparison with PDFium runs by hand** (#994). `Pragmatic.Pdf.Comparison.Benchmarks` times Pragmatic.Pdf's
page rendering against PDFium on a page set, after checking the two drawings agree (`verify` runs that check alone).
Like the imaging comparison it is not in `SUITES`. Run each renderer alone, in both orders, as its class comment shows.

## Fuzzing

The parsers that read untrusted input (`docs/security/untrusted-input.md`) are fuzzed two ways (#158):

- **Property tests with FsCheck**, in the module's hermetic suite, so every gate runs them. Each property states
  the parser's declared outcomes (a value, or its own refusal) and holds for arbitrary input.
- **Coverage-guided fuzzing with SharpFuzz and libFuzzer**, every night (`.github/workflows/fuzz.yml`), one job
  per harness with its own corpus cache. The matrix is `node scripts/fuzz.mjs --list-json`, so a new harness joins
  the night without a change to the workflow.

A harness is a `*.Fuzz` project in the module's `fuzz/` folder (`Pragmatic.Agent/fuzz/Pragmatic.Agent.Fuzz`):

- its `fuzz.json` names each target, the assemblies it reaches, and optionally a `"dict"`;
- `FuzzTargets.All` maps the same names to code;
- `Corpus/<target>/` holds the seeds a run starts from;
- `Regressions/<target>/` holds every input that once crashed;
- `Dictionaries/<target>.dict` holds the tokens libFuzzer inserts whole (`-dict`).

A target that parses through System.Text.Json needs a dictionary. The parser is not instrumented, so coverage
barely moves while the bytes are being read, and blind mutation rarely produces a well-formed `null` or a number
past `int`. On `gossip-datagram`, three runs of 120 s per side (#321): a seeded overflow on `incarnation` was found
in 2 of 3 runs with the dictionary and 0 of 3 without, a seeded `"id": null` in 1 of 3 and 0 of 3. Both crashing
inputs carried a dictionary token. The dictionary raises the odds; it does not make a JSON defect certain to be
found in one night.

The module's tests check that the two lists of names agree, and replay every seed and regression through its
harness, so a fixed crash stays fixed in the gate.

```bash
node scripts/fuzz.mjs --list
node scripts/fuzz.mjs frame-codec --seconds 300
```

libFuzzer needs Linux. Elsewhere the script runs itself in the .NET SDK image, on a copy of the repository, and
leaves the grown corpus and any crash under `artifacts/fuzz/<target>/`.

A crash fails the run. Its input goes under `Regressions/<target>/` with the fix, in the same change.

**Adding a target:**
1. Write a harness that returns on the parser's declared outcomes and throws on anything else.
2. Add it to `FuzzTargets.All` and `fuzz.json`.
3. Seed `Corpus/<target>/` with a few valid inputs. A JSON target also gets `Dictionaries/<target>.dict`: the
   grammar's tokens, the property names it reads, and numbers at the edges of their types.
4. Write the property tests beside the module's other tests.

**`fast` is not the gate.** It builds incrementally, on purpose, to stay quick. Use `all` before you
commit.

## Images and PDF pages, compared visually

An image or a PDF page is right when it looks right, and "it decodes" or "it opens" does not show that (#1014).
`shared/VisualTesting/` is a test-only library that a test project asks for: `<IncludeVisualTesting>true</IncludeVisualTesting>`,
or `<IncludeVisualTestingPdf>true</IncludeVisualTestingPdf>` for the PDF page rasteriser as well, which brings
PDFium (PDFiumCore) along. It ships in no package.

- **Metrics**: per-channel largest and mean absolute difference, PSNR, SSIM (Gaussian window 11, σ 1.5, on Rec. 601
  luma or on one channel) and CIEDE2000 over sRGB converted to L\*a\*b\*. Each matches an independent implementation
  on committed fixtures, in `shared/VisualTesting.Tests`: scikit-image and NumPy to 1e-9 (`References/metrics.json`
  names the versions that computed it), and CIEDE2000 the 34 pairs Sharma, Wu and Dalal published, to their four
  decimals. A metric nobody checked is not used.
- **A failed comparison leaves something to look at.** `VisualComparison.AssertSimilar` writes the actual, the
  expected and a difference image amplified eight times under `artifacts/visual/` (or `PRAGMATIC_VISUAL_OUTPUT`),
  and its message gives every metric, its bound and the 16 × 16 region where the two differ most. CI uploads that
  directory as `visual-differences` when the gate fails.
- **PDF pages become images through PDFium**, an independent renderer, at a fixed resolution with fixed rendering
  flags (`PdfPageRasterizer`). A document that embeds its fonts renders the same anywhere; one that does not is drawn
  with whatever the machine substitutes, and is no reference to compare across machines.
- **Lossy output is measured against its source**, decoded by an independent decoder, beside the encoder it replaces
  at the same setting and at the same file size (`TheJpegEncoderHoldsItsQualityTests`).

**References carry their provenance.** Every reference sits next to the tests that use it, with an entry in the
`references.json` beside it: where it comes from (`origin`), under what terms (`licence`), what produced it, a tool
and its version (`producedBy`), and when (`date`). `ReferenceManifest.AssertComplete` fails on a file with no entry,
an entry with no file, or an entry missing a field; each directory of references has a test that calls it.

**A reference is never produced by the code it checks.** They are written by `scripts/visual-references.py`, from
scikit-image, Pillow and NumPy:

```bash
python -m venv artifacts/visual-venv      # once, under the ignored artifacts/
artifacts/visual-venv/Scripts/python -m pip install scikit-image pillow   # bin/ instead of Scripts/ on Linux
artifacts/visual-venv/Scripts/python -I scripts/visual-references.py photographs   # Pragmatic.Imaging.Tests/References/Photographs
artifacts/visual-venv/Scripts/python -I scripts/visual-references.py metrics       # shared/VisualTesting.Tests/References
artifacts/visual-venv/Scripts/python -I scripts/visual-references.py icc           # Pragmatic.Imaging.Tests/References/Icc: LittleCMS's conversions
artifacts/visual-venv/Scripts/python -I scripts/visual-references.py exif          # Pragmatic.Imaging.Tests/References/Exif: ExifTool's test images and what it reads (needs Perl 5)
artifacts/visual-venv/Scripts/python -I scripts/visual-references.py exif-written  # …/Exif/exiftool-written.json: what ExifTool reads from the EXIF the module writes
artifacts/visual-venv/Scripts/python -I scripts/visual-references.py xmp           # Pragmatic.Imaging.Tests/References/Xmp: ExifTool's XMP test images and packets, and what it reads
artifacts/visual-venv/Scripts/python -I scripts/visual-references.py xmp-written   # …/Xmp/exiftool-written.json: what ExifTool reads from the XMP the module writes
artifacts/visual-venv/Scripts/python -I scripts/visual-references.py iptc          # Pragmatic.Imaging.Tests/References/Iptc: ExifTool's IPTC test images, files it writes, and what it reads
artifacts/visual-venv/Scripts/python -I scripts/visual-references.py iptc-written  # …/Iptc/exiftool-written.json: what ExifTool reads from the IPTC the module writes
artifacts/visual-venv/Scripts/python -I scripts/visual-references.py webp-written  # …/Exif/webp-written.json: what ExifTool reads from the EXIF and XMP the module writes into WebP
artifacts/visual-venv/Scripts/python -I scripts/visual-references.py tiff-written  # …/Exif/tiff-written.json: what ExifTool reads from the EXIF, XMP and IPTC the module writes into TIFF
artifacts/visual-venv/Scripts/python -I scripts/visual-references.py operations    # Pragmatic.Imaging.Tests/References/Operations: tone by NumPy and SciPy, geometry by scikit-image and Pillow, filters by SciPy and scikit-image
artifacts/visual-venv/Scripts/python -I scripts/visual-references.py analysis      # Pragmatic.Imaging.Tests/References/Analysis: histograms by NumPy, hashes by ImageHash (pip install ImageHash)
artifacts/visual-venv/Scripts/python -I scripts/visual-references.py placeholders  # Pragmatic.Imaging.Tests/References/Placeholders: BlurHash and ThumbHash by their reference implementations (Node on the path; pip install blurhash)
artifacts/visual-venv/Scripts/python -I scripts/visual-references.py smartcrop     # Pragmatic.Imaging.Tests/References/SmartCrop: libvips's smartcrop (pip install "pyvips[binary]")
artifacts/visual-venv/Scripts/python -I scripts/visual-references.py jpeg          # Pragmatic.Imaging.Codecs.Tests/References/Jpeg: one JPEG of each kind libjpeg-turbo writes through Pillow
artifacts/visual-venv/Scripts/python -I scripts/visual-references.py ccitt         # Pragmatic.Imaging.Codecs.Tests/References/Ccitt: CCITT G3 and G4 streams libtiff writes through Pillow
artifacts/visual-venv/Scripts/python -I scripts/visual-references.py mupdf-pages   # Pragmatic.Documents.Pdf.Tests/References/MuPdf: the PDF reference set, each page as MuPDF draws it (needs Docker)
```

The JBIG2 references (`Pragmatic.Imaging.Codecs.Tests/References/Jbig2`) need jbig2enc, jbig2dec and a Java runtime,
so they are made in a container instead, pinned to the packages and the jar its Dockerfile names:

```bash
docker build -t pragmatic-jbig2-references scripts/jbig2-references
docker run --rm -v <repository>:/repo pragmatic-jbig2-references
```

`make-references.py` codes most streams with its own MQ coder, to reach the templates, adaptive pixels and segment
forms jbig2enc never writes, and keeps one only when jbig2dec decodes it back to the image coded. Where jbig2dec
departs from T.88 (`JBIG2DEC_DIFFERS`, with the reason), the reference is the image coded, and the script requires
Apache PDFBox's decoder to agree with it and jbig2dec still to differ.

The JPEG 2000 references (`Pragmatic.Imaging.Codecs.Tests/References/Jpeg2000`) are made the same way, by OpenJPEG's
`opj_compress` and `opj_decompress` at the version the Dockerfile pins:

```bash
docker build -t pragmatic-jpeg2000-references scripts/jpeg2000-references
docker run --rm -v <repository>:/repo pragmatic-jpeg2000-references
```

A lossless case is kept only when OpenJPEG decodes it back to the image coded, and the suite requires the same
samples; a lossy case is OpenJPEG's floating-point decode, which the suite allows to differ by one level.

The JPEG 2000 conformance files of ITU-T T.803 are not committed: their licence does not say they may be redistributed.
A change to the decoder is checked against them by hand, and the pull request says it was:

```bash
node scripts/jpeg2000-conformance/fetch.mjs <folder outside the repository>
dotnet run -c Release --project Pragmatic.Imaging/benchmarks/Pragmatic.Imaging.Benchmarks -- jpeg2000-conformance <folder>
```

The first downloads the class 1 codestreams and references from openjpeg-data at a pinned commit; the second decodes
each one and compares it with its reference within the peak error and mean squared error OpenJPEG's own conformance
tests allow, and exits non-zero when one is outside them.

The scripts write the files and their manifest entries together. No test runs them: a regenerated reference is a
change in the diff of its pull request, read like any other.

`exif-written` is the one command that runs Pragmatic code, because what it checks is a writer: it has
`ExifIsWrittenAsExifToolReadsItTests` write its files into a temporary directory (`PRAGMATIC_EXIF_WRITTEN_TO`), has
ExifTool read them, and commits only ExifTool's reading with each file's SHA-256. The written files are not kept; the
test writes them again and fails when their hash is not the one ExifTool read.

## The three traps this replaces

**1. An incremental build hides errors.** MSBuild does not re-evaluate projects it considers
up to date, so `--warnaserror` only inspects what happened to be rebuilt. The same sources have
reported **0 errors** incrementally and **14** clean. Every gate tier builds with
`--no-incremental`.

The gate also pins the version (`-p:MinVerVersionOverride`). MinVer shells out to git once per project,
and across 150+ projects one invocation sporadically fails with `MINVER1007: git is not present in PATH`
(failing the build for a reason that has nothing to do with the code). The gate compiles and tests, it
never packs, and snapshot tests already scrub the version, so a fixed value costs nothing.

Corollary for measuring a baseline: compare **clean against clean**. Comparing a clean build (with your
changes) to an incremental one (without) makes pre-existing errors look like your regression, which is
exactly the wrong turn that cost a diagnostic round.

**2. Container suites in parallel exhaust Docker.** Eleven test projects start Testcontainers. Run
together they saturate the daemon; tests then fail on container start-up, and the failure reads like a
code regression. Once, 26 tests failed this way while every single suite passed in isolation. On a
developer machine it can take the whole host down.

Those projects declare it themselves:

```xml
<PropertyGroup>
  <RequiresDocker>true</RequiresDocker>
</PropertyGroup>
```

`check.mjs` reads that property: marked projects run **sequentially**, everything else in parallel.
**If you add a Testcontainers fixture to a test project, add this property too**: otherwise the
project rejoins the parallel pool and the saturation comes back. A list kept inside the script would
have drifted the first time someone forgot; a property next to the project is visible when you open it.

**2-bis. Serialising is not enough: the daemon also accumulates.** With the suites running one at a
time, Docker still degraded after about seven of them: the last four suites reported failures while
*every hermetic test inside them passed*, and afterwards the daemon stopped answering `docker version`
altogether. Testcontainers removes its containers via Ryuk, but not always promptly, and the leftovers
add up. The `docker` tier prunes stopped containers and unused volumes between suites, and, if a
suite fails, checks whether Docker is still answering before blaming the code. Measured with eleven
suites: with the prune the tier reaches the end of all of them (1,991 passed, 0 red); without it, it
gives out around the seventh.

Even so, those eleven suites are hard on the daemon: it had to be restarted twice while this was being
worked out. If it stops answering, no amount of retrying inside the gate will help; restart Docker.

How to tell the difference yourself, without Docker: count the tests that need a container and compare.
When the daemon died, the failures matched that set *exactly*: `Persistence.EFCore` 22 failed against
11+11 container tests, `Migrations` 38 against 19 inherited scenario tests × 2 providers,
`Messaging` 2 against 2. Not one hermetic test fell over. A real regression has no reason to hit every
container test and spare the 625 hermetic ones in the same assembly.

**3. A CI job can be dead without anyone noticing.** Two jobs referenced solution files that do not
exist (`Pragmatic.Showcase/Pragmatic.Showcase.slnx`, `Pragmatic.Persistence.EFCore/…`) and were gated
on `if: github.event_name == 'pull_request'`. With a trunk-based flow there are no pull requests, so
they never ran and never failed. `--tier verify` fails when CI names a path the repo lacks, including
paths assembled from a matrix, since skipping those is precisely how such a job hides.

## What a red run leaves behind

Every red run writes `artifacts/gate/failures-<instant>.json`: **one file per red run**, not one that
is overwritten, because a flake is a comparison between runs and a "last failure" file can only answer
about the most recent one. The last 20 are kept.

Each failed suite carries two things per test, and they are not alternatives:

- `tests`: the same capped line the terminal printed. It stays capped: a failing full run prints up to
  ten of them, and a wall of frames is how the names stop being read.
- `details`: the runner's own account, the whole message and the stack, with the file and line of each
  frame, from the test's outcome line to the next test's, capped at 40 lines.

⚠️ With only the first, the record would hold exactly as much as the terminal does, which is the
thing it exists to outlive. The capped line is the test's name and the start of its
failure message; when the failure is an exception thrown by something the test called, the cause is
in the stack, below the message. Re-running a slow container suite to see that frame costs minutes
each time; the record already has it.

⚠️ The capture is by **position** and never by label. "Non superato" here is "Failed" in CI, and the
labels inside a block ("Messaggio di errore", "Analisi dello stack") are translated too. What
identifies a test's outcome line is the duration in brackets at its end, and the detail blocks are
**interleaved** with the passing tests, so "until the next blank line" would have kept nothing. The
cases in `scripts/failure-record.test.mjs` are driven by `scripts/fixtures/dotnet-test-red-it-IT.txt`,
a real run's captured output, because a shape checked only against invented strings can match
nothing on a real run and still pass.

### A test that stops making progress

Every suite runs with `--blame-hang-timeout 15m`: a test the runner has not heard from for 15 minutes
has its test host stopped. The suite is red, and the line under it names the test that was running.
Before this, a hung container suite held its CI job until the job's 45-minute timeout cancelled it,
and the log said only "The operation was canceled".

⚠️ An aborted run's counts lie. The runner prints `Total tests: Unknown` and a `Passed:` count, and
no `Failed:` line at all, so a suite read for its counts alone is green. The gate reads the abort
itself (`abortedRun` in `scripts/lib/failure-record.mjs`, against the captures in
`scripts/fixtures/dotnet-test-hang-*.txt`) and counts each test it names as failed. Test results,
the blame sequence file among them, go to `artifacts/test-results`, not into the test project.

## What "green" requires

- `dotnet build --warnaserror --no-incremental` over the solution: **0 errors**.
- Every hermetic suite green.
- Every sample project runs to exit 0 (`scripts/run-samples.mjs`, from the assemblies the clean build
  produced). A sample that cannot run here (a web host that serves until stopped, a consumer sample
  built against the published packages) is named with its reason in `scripts/samples-excluded.json`;
  an exclusion without a reason, or for a project that no longer exists, fails the run.
- Every container suite green, run one at a time.
- Docker unreachable is **not** a pass: the container tier reports failure rather than skipping quietly.
- No known vulnerability in any dependency, direct or transitive.
- A supply-chain scan that could not run is **not** a pass either: offline, a restore failure and a
  NuGet outage all return zero findings, which is exactly what a clean repo returns.
- Every tracked `.cs` under a `tests/` folder belongs to a project. ⚠️ The suites are discovered by
  walking for `*Tests.csproj`, so a folder of tests with **no** project file is not a suite that is
  missing from the solution; it is not a suite at all, and nothing else in the gate can see it. One
  such folder held two tests that had never run, and a repository-wide rename had edited them
. The check looks at the files instead of the projects and fails naming each one.

## Supply chain

`--tier full` and `--tier all` also run `scripts/supply-chain.mjs`, which uses the SDK's own
`dotnet list package`, with no extra tooling, to:

- write a **CycloneDX 1.6 SBOM per shipped package** plus an aggregate, into `artifacts/sbom/`
  (gitignored). The serial number is derived from the component set and no timestamp is emitted, so two
  SBOMs differ only when the dependencies did;
- **fail on any known vulnerability**, naming package, severity, project and advisory URL.

Verified by pointing it at a project pinned to `Newtonsoft.Json` 12.0.3 (GHSA-5crp-9r3c-p9vr): the check
fails and names it. A clean result means nothing was found, not that nothing looked.

The scan's result is ANDed with the test run rather than short-circuiting it, so one bad dependency does
not hide whatever the suites would have said.

**Cost, and what it implies.** Cold, the step is **~190 seconds**, most of it querying the vulnerability database for 313 projects. It does not run in
`--tier fast`, which is the dev loop.

**It is cached on the dependency graph.** Both halves answer a question about the graph, so an unchanged
graph has an unchanged answer. The key is a SHA-256 over the *content* of `Directory.Packages.props`,
`Directory.Build.props`/`.targets`, `NuGet.config`, `global.json` and **every `.csproj` in the tree**;
the cache is `artifacts/supply-chain.cache.json`, which is gitignored, so **CI is always cold**.
Measured: 189.5s cold, **0.2s** warm, and back to 199s the moment one byte of `Directory.Packages.props`
changes.

Two asymmetries make it a cache and not a way of not looking:

- **only a green result is ever cached.** A run that found a vulnerability, or that could not run at
  all, is repeated every time. Reusing "it was fine an hour ago" is how a gate starts answering from
  memory instead of from the world.
- **the SBOM is keyed on content alone; the scan is keyed on content AND age.** The SBOM is a pure
  function of the graph. The scan is not (the advisory database moves under a graph that has not), so
  a clean scan is reused for at most **12 hours** (`SCAN_MAX_AGE_MS`). The SBOM half is additionally
  skipped only while the documents it would have written are still in `artifacts/sbom/`.

**The line says which of the two it is**, because a reused verdict and a fresh one are not the same
news:

```
  known vulnerabilities … scanned  none
  known vulnerabilities … reused   none, from a scan 30 min ago on the same dependency graph — rescans after 12h
```

Twelve hours is a working day: a session pays one scan and reuses it until it ends, and the next day
pays another. The rule is measured (`scripts/supply-chain.test.mjs`, which the gate runs as
**`a clean scan stops being reusable`**), so deleting the age check fails a test instead of passing
unnoticed.

⚠️ **The window it bounds is local.** CI is always cold, and `ci.yml` triggers on push to `main` and
on pull requests only: there is no schedule. So a repository nobody touches is not scanned at all,
whatever this constant says, and the first push after a quiet week is when an advisory published
during it is heard. Closing that needs a scheduled workflow, not a shorter cache.

To force a full pass, delete `artifacts/supply-chain.cache.json`. There is deliberately no flag: a
switch that turns off a security check gets used routinely, and then the check exists only in the belief
that it runs. What the cache removes is the repetition, not the check.

The consequence worth knowing before it surprises you: **`--tier full` and `--tier all` need network
access** on any run where the graph changed or the scan aged out. Offline with an unchanged graph the
cached answer stands; offline with a changed one, the gate says it could not run, which is not a pass.

### Lock files

Central package management fixes the versions a project asks for, not what a restore brings back: a
package re-published under the same version, or a transitive version resolved differently, restores
something else with no change in the repository. So every project in the solution commits a
`packages.lock.json`, which records each package's content hash, and **CI restores in locked mode**: a
resolution that differs from the committed file fails the restore instead of building something else.

`Directory.Build.props` turns the lock files on everywhere and locked mode on when `CI` is `true`
(GitHub Actions sets it), which also reaches the restores `dotnet build` and `dotnet test` run on their
own; the workflows' `dotnet restore` lines say `--locked-mode` as well. Locally a restore is not locked
and updates the files. After changing a package in `Directory.Packages.props`, regenerate them and commit
them with the change:

```bash
dotnet restore Pragmatic.Design.slnx --force-evaluate
```

The SDK adds `Microsoft.NET.ILLink.Tasks` to the trimmable projects at the version of the runtime it
bundles: 10.0.303 writes 10.0.11, 10.0.402 writes 10.0.13. Left to the SDK, every restore by a newer one
rewrote the lock files, an IDE included, which does it in the background (#301). `Directory.Build.targets`
pins that version (`PinILLinkPack`) for each target framework, net10.0 and net11.0, so the lock files are the
same whichever SDK of the band restores them. Pinning net10.0 alone was not enough: a CI runner image that carried
SDK 11.0.101 next to the 11.0.100 in `global.json` resolved net11.0 to 11.0.1, and every locked restore failed.
Updating the SDK means changing `global.json`, moving the pin to the version the new SDK bundles, and
regenerating the lock files, in the same commit.

`global.json` says `rollForward: feature`. `setup-dotnet` installs the exact version for it (only the
`latest…` policies make it install the newest SDK), and a clone still builds with any newer 11.0 SDK. The
SDK is 11 since some packages also target net11.0 (#832); it compiles the net10.0 targets too, and CI
installs SDK 10.0.404 beside it for the .NET 10 runtime the suites run on.

`--tier full` fails when a project in the solution has no lock file, a lock file has no project, a
workflow restores without `--locked-mode`, `global.json` names no `rollForward` or one that would let CI
install another SDK (`latest…`) or leave 10.0 (`minor`, `major`), the trimmer is not pinned, the pin is
not what the SDK in `global.json` bundles (checked where that SDK is installed, as in CI), or the lock
files resolve ILLink.Tasks, on any target framework, at more than one version, at one other than the pin, or
with no pin for that framework
(**`every restore locked to a packages.lock.json`**,
`scripts/lock-files.mjs`). The AOT smoke projects and the consumer samples are outside the solution and
write no lock file: CI does not restore them, the smoke scripts restore for a runtime identifier, and the
consumer samples do not inherit the repository's build properties at all.

The repository projects a smoke references do have lock files, and the smoke's restore runs for them too,
for the same runtime identifier. Written to the committed file, that restore would add a
runtime-identifier section to each of them: `--tier aot` used to leave 31 lock files changed. The smoke
scripts therefore publish with `-p:PragmaticAotSmokeRestore=true`, a global property that reaches every
referenced project, and `Directory.Build.props` then sends their lock file to
`obj/packages.aot-smoke.lock.json`. After `--tier aot`, `git status` shows no lock file changed. Switching
lock files off for that restore is not an option: NuGet refuses it (NU1005) while a committed lock file
exists.

## Notes

- Some suites are load-sensitive without needing Docker (`Pragmatic.Jobs.Tests` uses lease-based
  locking and can miss timings under a fully loaded machine). If a suite is red in a parallel run,
  re-run it alone before concluding anything.
- A flaky suite is not proven fixed by one green run. The outbox race in `Pragmatic.Messaging.Tests`
  appeared roughly once in three; it took five consecutive green runs to be reasonably confident, and
  that is evidence, not proof.
- `JobLeaseIntegrationTests.RecurringStore_TryClaimDueAsync_OnlyOneHostWinsATick` is **not
  reproducible** as flaky: **20/20 green run alone, plus five `--tier all` runs where its suite passed
  510/510**: 25 observations, no red. It is 8 tasks racing one compare-and-swap, so it is
  load-sensitive exactly like the note above. Not reproducible is a different claim from fixed, and
  calling it flaky needs a red run to point at, not a memory of one.
