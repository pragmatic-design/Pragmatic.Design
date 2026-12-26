/**
 * The packages a build wrote, by id.
 *
 * Every project the build files do not recognise as a generator, analyzer, test, benchmark or sample is
 * a runtime library, and a runtime library packs on build: a developer tool added outside those shapes
 * would reach the feed on the next publish-local. The gate reads what its own build packed, and nothing
 * but Pragmatic.* may be there.
 *
 * Only files written since the build started count: the output folder keeps packages from builds long
 * gone.
 */
import { existsSync, readdirSync, statSync } from 'node:fs';
import { join } from 'node:path';

/** `Pragmatic.Result.0.0.0-gate.nupkg` → `Pragmatic.Result`: everything before the first numeric segment. */
export function packageId(fileName) {
  return fileName.replace(/\.nupkg$/, '').replace(/\.\d+\.\d+\.\d+.*$/, '');
}

function nupkgsUnder(dir) {
  if (!existsSync(dir)) return [];
  return readdirSync(dir).flatMap((name) => {
    const full = join(dir, name);
    if (statSync(full).isDirectory()) return nupkgsUnder(full);
    return name.endsWith('.nupkg') ? [full] : [];
  });
}

/** The `.nupkg` files written under `root` at or after `since` (ms since the epoch). */
export function packagesWrittenSince(root, since) {
  return nupkgsUnder(root).filter((file) => statSync(file).mtimeMs >= since);
}

/** The ids of the packages written under `root` at or after `since` (ms since the epoch). */
export function packedSince(root, since) {
  return packagesWrittenSince(root, since).map((file) => packageId(file.split(/[\\/]/).pop()));
}

/**
 * The native assets a package carries, sorted. Every engine in the repository is managed: the imaging
 * library went with #991 and the PDF one with #851, and the build, the stamps and the attestations that
 * kept a native binary tied to its source went with them. A native file in a package would be one nothing
 * here builds, tests or attests.
 */
export function nativeAssets(entryNames) {
  return entryNames.filter((entry) => /^runtimes\/[^/]+\/native\/[^/]+$/.test(entry)).sort();
}
