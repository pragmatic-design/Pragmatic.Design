/**
 * Which CI job runs which hermetic suite (`check.mjs --tier hermetic --shard k/n`).
 *
 * The hermetic suites ran inside the gate job, two at a time on the runner's four cores, after a clean build of the
 * solution: 15 to 20 minutes of suites after 9 to 11 of build, a job of 22 to 39 minutes against a limit of 40. Split
 * across three jobs that start beside the build, each builds only its own suites and what they reference, as a
 * container shard does (#197), and runs a third of the suites.
 *
 * Unlike the container shards (docker-shards.mjs), the split is computed, not written out: the longest suite first,
 * each into the shard with the least work so far. There are over a hundred hermetic suites and a new one is added
 * often; computed from the suites on disk, every suite is in exactly one shard by construction, and none can be left
 * out of a map nobody updated. The log of each shard job lists the suites it ran.
 *
 * The durations are the CI runner's, in seconds, from the gate of run 47260696403 (2026-12-04), two suites at a
 * time. Only the suites over ten seconds are listed: every other suite, and a suite not measured yet, counts as
 * `UNLISTED_SECONDS`, the median of that run. Remeasure from a newer run when one shard's suites take well longer
 * than another's.
 */
export const HERMETIC_SECONDS = {
  'Pragmatic.SourceGenerator.Tests': 268,
  'Pragmatic.Composition.HostWiring.Tests': 186,
  'Pragmatic.Imaging.Tests': 138,
  'Pragmatic.Actions.Tests': 95,
  'Pragmatic.Agent.Tests': 84,
  'Pragmatic.Endpoints.Tests': 75,
  'Pragmatic.Mapping.Tests': 71,
  'Pragmatic.Abstractions.Tests': 61,
  'Pragmatic.Imaging.Codecs.Tests': 61,
  'Pragmatic.Documents.Pdf.Tests': 48,
  'Pragmatic.Validation.Tests': 38,
  'Pragmatic.Composition.Tests': 31,
  'Pragmatic.Jobs.Tests': 24,
  'Pragmatic.Internationalization.Tests': 22,
  'Pragmatic.Configuration.Tests': 21,
  'Pragmatic.Patch.Tests': 19,
  'Pragmatic.Caching.Tests': 16,
  'Pragmatic.Result.Tests': 13,
  'Pragmatic.Temporal.CodeFixers.Tests': 13,
  'Pragmatic.Authorization.Tests': 12,
  'Pragmatic.Migrations.Core.Tests': 12,
  'Pragmatic.SourceGenerator.CodeFixers.Tests': 11,
};

/** What a suite not in `HERMETIC_SECONDS` counts for: the median suite of the measured run. */
export const UNLISTED_SECONDS = 5;

/** How many jobs CI runs the hermetic suites in; the matrix in ci.yml has to say the same. */
export const HERMETIC_SHARD_COUNT = 3;

/**
 * The suites split into `count` shards, balanced by duration: longest first, each into the shard with the least work
 * so far, the lower shard on a tie. Ties between suites of the same duration are broken by name, so every job that
 * computes the split from the same suites gets the same one.
 *
 * @param {string[]} suites the names of the hermetic test projects
 * @param {number} count
 * @returns {string[][]}
 */
export function hermeticShards(suites, count = HERMETIC_SHARD_COUNT) {
  if (!Number.isInteger(count) || count < 1) throw new Error(`a split into ${count} shards`);
  const seconds = (name) => HERMETIC_SECONDS[name] ?? UNLISTED_SECONDS;
  const ordered = [...new Set(suites)].sort((a, b) => seconds(b) - seconds(a) || (a < b ? -1 : a > b ? 1 : 0));
  const shards = Array.from({ length: count }, () => ({ names: [], seconds: 0 }));
  for (const name of ordered) {
    let least = shards[0];
    for (const shard of shards) if (shard.seconds < least.seconds) least = shard;
    least.names.push(name);
    least.seconds += seconds(name);
  }

  return shards.map((shard) => shard.names);
}

/**
 * Reads `--shard k/n` for the hermetic suites. `n` has to be `HERMETIC_SHARD_COUNT`: a CI matrix of another width
 * would run some suites twice and leave others out, with every job green.
 *
 * @param {string} value
 * @param {string[]} suites the names of the hermetic test projects
 * @returns {{ index: number, names: string[] }}
 */
export function parseHermeticShard(value, suites) {
  const m = /^(\d+)\/(\d+)$/.exec(String(value));
  if (!m) throw new Error(`--shard takes k/n, as in 1/${HERMETIC_SHARD_COUNT}; got '${value}'`);

  const k = Number(m[1]);
  const n = Number(m[2]);
  if (n !== HERMETIC_SHARD_COUNT) throw new Error(`--shard ${value}: ${n} shards asked for, the hermetic suites are split in ${HERMETIC_SHARD_COUNT}`);
  if (k < 1 || k > n) throw new Error(`--shard takes k/n with k from 1 to ${n}; got '${value}'`);

  return { index: k - 1, names: hermeticShards(suites, n)[k - 1] };
}
