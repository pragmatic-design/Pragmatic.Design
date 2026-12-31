/**
 * Which CI job runs which container suite (`check.mjs --tier docker --shard k/n`).
 *
 * The container suites run one at a time because, together, they exhaust one host's Docker. Jobs on
 * separate runners do not share a Docker, so CI splits the suites across three jobs and keeps each job
 * sequential. One job of twenty suites took ~24 minutes after a ~6-minute build and ran after the gate;
 * three jobs beside the gate take the longest of them.
 *
 * The map is written out, not derived from a hash of the name, so that a reader can find where a suite
 * runs and the shards stay balanced by what the suites cost. The durations below are the CI runner's, run
 * 38082703243 (2026-10-10); rebalance from a newer run when a shard grows well past the others.
 *
 * A container suite in no shard would stop running in CI without a word: the full tier fails on it
 * (`shardProblems`), as it fails on a shard that names a suite that no longer exists.
 */
export const DOCKER_SHARDS = [
  // ~398 s
  [
    'TimeOff.IntegrationTests', //            6m 11s
    // On net10.0 and net11.0 since #923: 32s for both runs on a developer machine (2026-11-21), 25s for one on the runner before.
    'Invoicing.IntegrationTests', //            25s
    'Pragmatic.Configuration.Redis.Tests', //    2s
    // Five databases (PostgreSQL, SQL Server with full-text, MySQL, Oracle, SQLite): 3m 28s on a developer machine
    // (2026-10-23), not yet measured on the runner. Here because this shard was the lightest.
    'Pragmatic.Persistence.Sql.Core.Tests',
    // Two boundaries on two engines (SQLite in process, one standalone MongoDB), not yet measured on the runner. Here because this shard
    // was the lightest (15m 57s against 15m 59s and 16m 04s, the pull request of the documents engine's bridge, 2026-10-24).
    'Pragmatic.Persistence.Boundaries.Tests',
    // One host under the snake_case naming convention, a boundary on each engine (one PostgreSQL, one standalone MongoDB): 8s on a developer
    // machine (2026-12-13), not yet measured on the runner. Here beside the boundaries suite, which has the same shape.
    'Pragmatic.Persistence.NamingConvention.Tests',
  ],
  // ~403 s
  [
    'Casework.IntegrationTests', //            3m 03s
    'Warehouse.IntegrationTests', //           1m 33s
    'Pragmatic.Messaging.Tests', //            1m 09s
    'Pragmatic.Configuration.Aws.Tests', //      31s
    'Pragmatic.Privacy.E2E.Tests', //            27s
    // The Sql bridge on the same five databases, not yet measured on the runner. Here because this shard was the lightest
    // (12m 09s against 19m 32s and 15m 56s, run 40066188335, 2026-10-24).
    'Pragmatic.Persistence.Sql.Tests',
    // MongoDB, a MongoDB replica set and the Cosmos DB emulator, not yet measured on the runner. Here because this shard was the
    // lightest (14m 36s against 18m 13s and 16m 30s, the pull request of the engines' shared assembly, 2026-10-24).
    'Pragmatic.Persistence.Documents.Core.Tests',
    // The documents samples on a standalone MongoDB and the Cosmos DB emulator: 1m 09s on a developer machine (2026-10-24), not yet measured on
    // the runner. Here beside the documents suite, whose servers it starts the same way.
    'Pragmatic.Persistence.Documents.Samples.Tests',
    // The Showcase's integration suite on the Sql host (#535), one PostgreSQL: 1m 36s of tests on a developer machine (2026-11-08), not yet
    // measured on the runner. Here because this shard was the lightest (17m 05s against 20m 24s and 17m 37s, PR #606's run).
    'Showcase.Sql.IntegrationTests',
  ],
  // ~407 s
  [
    // The documents engine's bridge on a MongoDB replica set and the Cosmos DB emulator, not yet measured on the runner. Here because this
    // shard was the lightest after shard 2 took the documents suite (16m 30s against 18m 13s, the pull request of the engines' shared assembly).
    'Pragmatic.Persistence.Documents.Tests',
    'Showcase.IntegrationTests', //            3m 00s
    'Pragmatic.Mapping.EFCore.Tests', //       1m 08s
    'Pragmatic.Migrations.Tests', //             40s
    'Conformance.Tests', //                      29s
    'Pragmatic.Persistence.EFCore.Tests', //     25s
    'Pragmatic.Configuration.Database.Tests', // 17s
    'Pragmatic.Events.Tests', //                 10s
    'Pragmatic.Caching.Redis.Tests', //           9s
    'Pragmatic.Configuration.Vault.Tests', //     9s
    'Showcase.Host.Distributed.Tests', //         8s
    'Showcase.Billing.Host.Tests', //             6s
    'Pragmatic.Configuration.Consul.Tests', //    6s
    // The Showcase host on each engine (#534), one PostgreSQL and one standalone MongoDB, not yet measured on the runner: ~7s and ~5s on a
    // developer machine (2026-11-06). Here because this shard was the lightest (12m 51s against 20m 34s and 15m 28s, PR #560's run).
    'Showcase.Host.Sql.Tests',
    'Showcase.Host.Documents.Tests',
    // The Showcase's integration suite on the documents host (#535), one standalone MongoDB: ~1m of tests on a developer machine
    // (2026-11-08), not yet measured on the runner. Here because this shard was the lightest after the Sql copy went to shard 2 (14m 00s
    // against 19m 13s and 21m 04s, PR #609's run).
    'Showcase.Documents.IntegrationTests',
    // veraPDF (#995) on the rendered files, one container for every flavour: ~18s on a developer machine with the image pulled
    // (2026-12-30), not yet measured on the runner. Here because this shard was the lightest (18m 46s against 23m 09s and 23m 58s,
    // run 52785857592). pyHanko (#996) on the long-term signatures joined it: one more container, built from a pinned Dockerfile,
    // ~10s of tests on a developer machine with the base image pulled (2026-12-31), not yet measured on the runner.
    'Pragmatic.Documents.Pdf.Conformance.Tests',
  ],
];

/**
 * What is wrong with `shards` against the container suites on disk: a suite in no shard, a name that is
 * not a container suite, a suite in more than one shard. Empty when the map is whole.
 *
 * @param {string[][]} shards
 * @param {string[]} suites the names of the projects that declare `<RequiresDocker>true</RequiresDocker>`
 * @returns {string[]}
 */
export function shardProblems(shards, suites) {
  const problems = [];
  const where = new Map();
  shards.forEach((names, i) => {
    for (const name of names) where.set(name, [...(where.get(name) ?? []), i + 1]);
  });

  for (const suite of suites) if (!where.has(suite)) problems.push(`${suite} requires Docker and is in no shard`);

  for (const [name, at] of where) {
    if (!suites.includes(name)) problems.push(`${name} is in shard ${at.join(', ')} and is not a container suite`);
    else if (at.length > 1) problems.push(`${name} is in shards ${at.join(' and ')}`);
  }

  return problems;
}

/**
 * Reads `--shard k/n`. `n` has to be the number of shards in the map: a CI matrix of a different width
 * would leave suites unrun, or run some twice, with every job green.
 *
 * @param {string} value
 * @param {string[][]} shards
 * @returns {{ index: number, names: string[] }}
 */
export function parseShard(value, shards) {
  const m = /^(\d+)\/(\d+)$/.exec(String(value));
  if (!m) throw new Error(`--shard takes k/n, as in 1/${shards.length}; got '${value}'`);

  const k = Number(m[1]);
  const n = Number(m[2]);
  if (n !== shards.length) throw new Error(`--shard ${value}: ${n} shards asked for, the map has ${shards.length}`);
  if (k < 1 || k > n) throw new Error(`--shard takes k/n with k from 1 to ${n}; got '${value}'`);

  return { index: k - 1, names: shards[k - 1] };
}
