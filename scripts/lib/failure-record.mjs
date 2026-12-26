/**
 * failure-record.mjs — what failed, kept past the terminal it was printed in.
 *
 * ⚠️ The names are not what is missing. `check.mjs` prints each failing test with its message and
 * the pool crowding at the time. Printed ONLY there, they live in a scrollback that has moved on, a
 * pipe through `grep`, a CI log nobody kept — and a failure that does not reproduce is then gone for
 * good: a test that fails on one `--tier full` run of four, its name gone past a filter, leaves only
 * a re-run, which comes back green and proves nothing.
 *
 * ONE FILE PER RED RUN, not one that is overwritten. A flake is a comparison between runs — the same
 * name twice, or two different names — and a single "last failure" file can only answer about the
 * most recent one. The last `KEEP` are retained; a directory that grows without limit is one nobody
 * opens.
 */
import { mkdirSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

/** How many red runs stay on disk. Enough to recognise a flake, few enough to read. */
export const KEEP = 20;

/** Lines of one failure's detail kept in the record. Past any message and its first frames. */
export const DETAIL_LINES = 40;

/**
 * The runner's `[FAIL]` marker, with the test's display name.
 *
 * ⚠️ The name runs to the marker, spaces included: a theory's display name carries its arguments
 * (`Encode(quality: 50, name: "a b.svg")`). Taken as one run of non-space characters, every failing theory
 * with arguments matched nothing and was recorded as a failure with no name (2026-12-26, three times).
 */
const FAIL_MARKER = /^\[xUnit\.net[^\]]*\]\s+(.+?)\s+\[FAIL\]\s*$/;

/**
 * The names of the tests that failed.
 *
 * The xUnit runner prints them regardless of MSBuild verbosity:
 *
 *   [xUnit.net 00:00:03.82]     Some.Namespace.SomeTests.The_Method [FAIL]
 *
 * ⚠️ The MSBuild summary line ("Non superati: 1. Superati: 184.") carries no names and is not matched.
 * An earlier version of this matched a "Non superato Name" shape that `dotnet test` never emits — it
 * was checked against invented strings rather than real output, so it silently found nothing every
 * time. Everything here is driven by `scripts/fixtures/dotnet-test-red-it-IT.txt`, which is a real
 * run's captured output.
 */
export function failedTestNames(out) {
  const names = [];
  for (const line of out.split(/\r?\n/)) {
    const m = line.match(FAIL_MARKER);
    if (m) names.push(m[1]);
  }
  return names;
}

/** How much of the reason the TERMINAL line carries. A terminal line is a line. */
export const TERMINAL_CAP = 160;

/**
 * One capped line per failed test — what the gate prints.
 *
 * ⚠️ It stays capped, and that is deliberate: a failing full run prints
 * up to ten of these, and a wall of frames is how the names stop being read. The detail belongs in the
 * record, which outlives the terminal; {@link failureDetails} is the parallel of this, not its
 * replacement.
 *
 * The reason is NOT on the lines after the `[FAIL]` marker — with several failures those are more
 * `[FAIL]` markers, and the messages arrive together in a summary block at the end. So each name is
 * looked up in that block instead, anchored on the test name and on the `…Exception` suffix, both of
 * which survive translation where the surrounding labels do not.
 */
export function failureLines(out, { cap = TERMINAL_CAP } = {}) {
  const lines = out.split(/\r?\n/);

  return failedTestNames(out).map((name) => {
    // The FIRST such line after the test's `[FAIL]` marker, not the last: the stack trace names the test
    // too, and anchoring on it lands among the frames where no message follows. After the marker, and not
    // from the top: on a suite with two targets the same name is printed PASSED first (#935).
    const failAt = lines.findIndex((l) => l.startsWith('[xUnit.net') && l.includes(name) && l.includes('[FAIL]'));
    const at = lines.findIndex((l, i) =>
      i > failAt && l.includes(name) && !l.startsWith('[xUnit.net') && !/^\s+at\s/.test(l));
    if (at < 0) return name;

    const reason = lines
      .slice(at + 1, at + 5)
      .map((l) => l.trim())
      .find((l) => /\w+(Exception|Error)\s*:/.test(l));

    return reason ? `${name} — ${reason.slice(0, cap)}` : name;
  });
}

/**
 * A line the runner prints for one test's outcome: `  <verdict> <Full.Test.Name> [6 ms]`.
 *
 * ⚠️ Recognised by POSITION and never by the verdict, which is translated — "Non superato" here,
 * "Failed" in CI, two words against one. What makes it this kind of line is the duration in brackets
 * at the end, which is why `[FAIL]` and `Messaggio di errore:` are not mistaken for one.
 *
 * ⚠️ **And the unit is not always `ms`.** A test slower than a second prints `[4 s]`; requiring `ms`
 * would leave it with no outcome line as far as the capture is concerned, and its detail null — on
 * `Pragmatic.SourceGenerator.Tests`, where the generator tests take seconds, most details would come
 * back empty. A fixture taken from a fast suite holds only milliseconds and cannot show it, which is
 * why there is a second fixture whose whole subject is `[4 s]`.
 */
function isOutcomeLine(line) {
  return /\[[^\]]*\d\s*(?:ns|µs|us|ms|s|m|h)\]\s*$/.test(line) && /\.\w/.test(line);
}

/**
 * For each failed test, the runner's own account of it: the message and the stack, verbatim.
 *
 * This is what the terminal cannot keep. `check.mjs` prints one capped line per test on purpose — a
 * failing full run prints up to ten of them, and a wall of frames is how the names stop being read —
 * so the record gets the rest, and a red run that does not reproduce stays diagnosable.
 *
 * ⚠️ **The blocks are interleaved with the passing tests**: there is no blank line after a failure's
 * detail, the next line is
 * `  Superato Some.Other.Test [4 ms]`. So a block runs from its own outcome line to the next outcome
 * line of any test — by position, per {@link isOutcomeLine} — capped at {@link DETAIL_LINES}.
 *
 * ⚠️ Anchored on the outcome line and not on the `[FAIL]` marker: the marker's own block is truncated
 * by the runner (`Stack Trace:` there is abbreviated and carries no `:line`), while the summary block
 * holds the full message and the frames with their file and line.
 */
export function failureDetails(out, { maxLines = DETAIL_LINES } = {}) {
  const lines = out.split(/\r?\n/);

  // ⚠️ One name can have several outcome lines: a suite on two target frameworks runs each test once per
  // target (#931), so a test green on net10.0 and red on net11.0 is printed PASSED first. Taking the first
  // outcome line with the name took the pass, whose block is empty or the run's summary, and every detail
  // came back null in the alpha.6 release run (#935). The failure's outcome line is the first with the
  // name AFTER its `[FAIL]` marker, which the runner prints in every locale.
  const failures = [];
  lines.forEach((line, i) => {
    const m = line.match(FAIL_MARKER);
    if (m) failures.push({ test: m[1], failAt: i });
  });

  return failures.map(({ test, failAt }) => {
    const target = targetAt(lines, failAt);
    const at = lines.findIndex((l, i) => i > failAt && l.includes(test) && isOutcomeLine(l));
    if (at < 0) return { test, target, detail: null };

    const end = lines.findIndex((l, i) => i > at && isOutcomeLine(l));
    const stop = end < 0 ? lines.length : end;
    const detail = lines.slice(at + 1, Math.min(stop, at + 1 + maxLines)).join('\n').replace(/\s+$/, '');

    return { test, target, detail: detail.length > 0 ? detail : null };
  });
}

/**
 * The target framework of the test run a line belongs to, from the run's own header: `dotnet test` on a
 * project with several targets runs them one after the other, each under a line naming its assembly
 * and `(.NETCoreApp,Version=v11.0)`, in any locale. Null when the output has no such header.
 */
function targetAt(lines, at) {
  for (let i = at; i >= 0; i--) {
    const m = lines[i].match(/\(\.NETCoreApp,Version=v(\d+\.\d+)\)/);
    if (m) return `net${m[1]}`;
  }
  return null;
}

/**
 * Whether a suite's output is a build that failed, rather than a test run.
 *
 * ⚠️ A compiler error in the output is not enough: a test that compiles generated code asserts on the
 * errors it finds and prints them in its failure message, `error CS0234` and all. Read that way, 29
 * failed tests of `Pragmatic.SourceGenerator.Tests` were reported as `BUILD` in the alpha.6 release run
 * (#935), and the console said nothing of which tests or why. A run that printed its test counts got
 * as far as running tests: its failures are tests.
 */
export function buildFailed(out) {
  const ranTests = /^\s*(?:Totale test|Total tests):\s+\d+/m.test(out)
    || /(?:Non superati|Failed):\s+\d+[.,]\s+(?:Superati|Passed):\s+\d+/.test(out);
  return !ranTests && /error (CS|MSB|NETSDK)\d+/.test(out);
}

/** Lines of a suite's output kept when its failure has no name. The end of the run, where the summary is. */
export const UNNAMED_TAIL_LINES = 80;

/**
 * The end of a suite's output, when the runner counts a failure that no `[FAIL]` line names; null
 * otherwise.
 *
 * ⚠️ Every name comes from a `[FAIL]` line ({@link failedTestNames}), and a failure can be counted
 * without one: a class or collection cleanup that throws, an exception after the test returned. On
 * 2026-10-07 that left a record with `"tests": []` beside `failed: 1`, and the rerun was green — the
 * same "printed, not kept" this file exists for, one layer down. A named failure keeps no tail: its
 * detail already says why, and a tail beside it would be noise.
 *
 * ⚠️ **The tail is the red run's, not the output's.** A suite on two targets runs them one after the
 * other, and when the red one runs first the end of the output is the green one: on 2026-12-26, twice
 * (#1235, #1237), the record kept 80 lines of passing tests and `Test Run Successful.` beside
 * `failed: 1`. So the window ends at the first summary that counts a failure, or at the abort, and the
 * end of the output is kept only when no such line is found.
 */
export function unnamedFailureTail(out, failed, { maxLines = UNNAMED_TAIL_LINES } = {}) {
  if (failed <= 0 || failedTestNames(out).length > 0) return null;

  const lines = out.replace(/\s+$/, '').split(/\r?\n/);
  const red = lines.findIndex(isRedSummary);
  const end = red < 0 ? lines.length : red + 1;
  const tail = lines.slice(Math.max(0, end - maxLines), end).join('\n');
  return tail.length > 0 ? tail : null;
}

/**
 * A line that says a run counted a failure or was aborted: the detailed block's `Failed: 1`, the one-line
 * shape's `- Failed: 1.`, or the abort, in English (the CI runner) and Italian (this machine).
 */
function isRedSummary(line) {
  return /(?:^|-)\s*(?:Non superati|Failed):\s+[1-9]/.test(line)
    || /^\s*(?:Test Run Aborted\.|Esecuzione dei test interrotta\.)\s*$/.test(line);
}

/**
 * Whether the test platform aborted the run, and the tests it says were running when it did.
 *
 * ⚠️ An aborted run is the one whose counts lie. When `--blame-hang-timeout` stops a test host, or the
 * host crashes, the runner prints "Total tests: Unknown" and a "Passed:" count, and no "Failed:" line
 * at all: read for its counts, a hung suite is a green one. The abort is announced in a line of its
 * own, followed by the names of the tests that were running; both are matched in English (the CI
 * runner) and Italian (this machine), from captures in scripts/fixtures.
 */
export function abortedRun(out) {
  const lines = out.split(/\r?\n/);
  const aborted = lines.some((l) => /^(Test Run Aborted\.|Esecuzione dei test interrotta\.)\s*$/.test(l.trim()));
  if (!aborted) return { aborted: false, running: [] };

  const header = lines.findIndex((l) =>
    /^(The test running when the crash occurred:|Test in esecuzione quando si è verificato l'arresto anomalo:)/.test(l.trim()));
  const running = [];
  if (header >= 0) {
    for (const l of lines.slice(header + 1)) {
      const name = l.trim();
      if (name.length === 0) break;
      running.push(name);
    }
  }

  return { aborted: true, running };
}

const PREFIX = 'failures-';

/** A filename-safe instant. */
function stamp(now) {
  return now.toISOString().replace(/[:.]/g, '-');
}

/**
 * Writes one red run's failures and prunes the old ones.
 *
 * @param {{dir: string, tier: string, only?: string|null, suites: Array<object>, now?: Date}} run
 * @returns {string} the path written
 */
export function record({ dir, tier, only = null, suites, now = new Date() }) {
  mkdirSync(dir, { recursive: true });

  const path = join(dir, `${PREFIX}${stamp(now)}.json`);

  writeFileSync(
    path,
    JSON.stringify({ when: now.toISOString(), tier, only, suites }, null, 2),
  );

  prune(dir);
  return path;
}

/**
 * Leaves the most recent {@link KEEP} records.
 *
 * The names sort chronologically because the stamp is ISO-8601 with its punctuation replaced, which
 * preserves the ordering — a numeric suffix would not, and neither would the file's mtime on a
 * checkout.
 */
export function prune(dir, keep = KEEP) {
  const found = readdirSync(dir)
    .filter((f) => f.startsWith(PREFIX) && f.endsWith('.json'))
    .sort();

  for (const stale of found.slice(0, Math.max(0, found.length - keep)))
    rmSync(join(dir, stale), { force: true });

  return found.length;
}
