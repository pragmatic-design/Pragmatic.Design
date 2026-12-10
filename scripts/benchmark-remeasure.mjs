/**
 * The second measurement of a row that failed the allocation ratchet (#1157).
 *
 * A run over hundreds of rows almost always has one outside its allowance: on #1156 three full runs failed, each on a different row the
 * change did not touch, with the code the same on both sides. Whatever moves those rows (the short counts, another thread of the process,
 * the runner) is not established; what is, is that it does not stay on one row. A real regression is a property of the code path and
 * allocates the same on every measurement. So a row that fails is measured once more, in the same job with the same counts, and the run
 * fails only on the rows that fail both times. Both figures go in the report.
 *
 * Only regressions are measured again. A row with no baseline, a baselined row that did not run and a class that measured nothing are
 * not noise in a figure, and fail as before.
 */
import { belongsTo } from './benchmark-selection.mjs';

/**
 * BenchmarkDotNet filters that run the methods of these rows and nothing else of their classes. A row of a generic class runs its method
 * for every type argument, and a parameterised one for every parameter: the filter matches the method, and the extra rows are not judged.
 */
export function remeasureFilters(names, classes) {
  const filters = new Set();
  for (const name of names) {
    const owner = classes.filter((c) => belongsTo(name, c)).sort((a, b) => b.length - a.length)[0];
    if (owner === undefined) throw new Error(`No listed class owns the row ${name}.`);
    const rest = name.slice(owner.length + 1).replace(/\(.*$/, '');
    const method = rest.slice(rest.lastIndexOf('.') + 1);
    filters.add(`${owner}.${method}`);
    filters.add(`${owner}<*>.${method}`);
  }
  return [...filters];
}

/**
 * The comparison after the failing rows were measured again. `again` holds the second figures by row; `toleranceOf(name, base)` is the
 * allowance of the second measurement, over the operations it was averaged on. A row fails when its second figure is beyond it too, or
 * when the second run did not measure it; a row within it moves to `cleared`, with both figures.
 */
export function confirmOnRemeasure(result, again, toleranceOf) {
  const confirmed = [];
  const cleared = [];
  for (const r of result.regressions) {
    const second = again[r.name];
    const row = { ...r, again: second };
    if (second !== undefined && second <= r.base + toleranceOf(r.name, r.base)) cleared.push(row);
    else confirmed.push(row);
  }
  const failed = confirmed.length > 0 || result.unbaselined.length > 0 || result.missing.length > 0
    || result.notRun.length > 0 || result.blind.length > 0;
  return { ...result, regressions: confirmed, cleared, failed };
}
