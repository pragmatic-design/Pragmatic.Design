/**
 * The split of the hermetic suites across CI jobs.
 *
 *   node --test scripts/hermetic-shards.test.mjs
 */
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { HERMETIC_SECONDS, HERMETIC_SHARD_COUNT, hermeticShards, parseHermeticShard } from './hermetic-shards.mjs';

const MEASURED = Object.keys(HERMETIC_SECONDS);
const SUITES = [...MEASURED, 'New.Tests', 'Small.A.Tests', 'Small.B.Tests', 'Small.C.Tests'];

test('every suite is in exactly one shard, a suite nobody measured included', () => {
  const shards = hermeticShards(SUITES);

  assert.equal(shards.length, HERMETIC_SHARD_COUNT);
  assert.deepEqual(shards.flat().sort(), [...SUITES].sort());
});

test('the split does not depend on the order the suites are found in', () => {
  assert.deepEqual(hermeticShards([...SUITES].reverse()), hermeticShards(SUITES));
});

test('the longest suites are spread, not stacked: no two of the three longest share a shard', () => {
  const longest = [...MEASURED].sort((a, b) => HERMETIC_SECONDS[b] - HERMETIC_SECONDS[a]).slice(0, 3);
  const shardOf = (name) => hermeticShards(SUITES).findIndex((names) => names.includes(name));

  assert.equal(new Set(longest.map(shardOf)).size, 3);
});

test('the shards are balanced within the longest suite', () => {
  const seconds = (names) => names.reduce((sum, name) => sum + (HERMETIC_SECONDS[name] ?? 5), 0);
  const loads = hermeticShards(SUITES).map(seconds);

  assert.ok(Math.max(...loads) - Math.min(...loads) <= Math.max(...Object.values(HERMETIC_SECONDS)));
});

test('k/n picks the k-th shard, counted from one', () => {
  assert.deepEqual(parseHermeticShard('2/3', SUITES), { index: 1, names: hermeticShards(SUITES)[1] });
});

test('an n that is not the number of shards is refused: the split and the CI matrix disagree', () => {
  assert.throws(() => parseHermeticShard('1/2', SUITES), /2 shards asked for, the hermetic suites are split in 3/);
});

test('a k outside 1..n, or a value that is not k/n, is refused', () => {
  assert.throws(() => parseHermeticShard('0/3', SUITES), /k from 1 to 3/);
  assert.throws(() => parseHermeticShard('4/3', SUITES), /k from 1 to 3/);
  assert.throws(() => parseHermeticShard('two', SUITES), /takes k\/n/);
});
