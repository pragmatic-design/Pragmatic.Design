/**
 * The libraries the benchmarks compare against are referenced by benchmark projects only, never by a shipped
 * package (#990).
 *
 *   node scripts/comparison-libraries.mjs <folder of .nupkg>     exit 1, naming each package and dependency
 *
 * Read from the packed .nuspec files, not the project files: the package is what a consumer restores, and a
 * dependency can reach it through a shared props file as well as a <PackageReference>.
 */
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { zipEntries, zipRead } from './package-markdown-links.mjs';

/**
 * Each library as the family of package ids it ships under: the id itself, or the id followed by `.` or `-`
 * (`SkiaSharp.NativeAssets.Linux`, `Magick.NET-Q8-AnyCPU`, `NetVips.Native.linux-x64`).
 */
export const COMPARISON_LIBRARIES = [
  'CAPCOM.REDox',
  'ClosedXML',
  'SixLabors.ImageSharp',
  'SkiaSharp',
  'Magick.NET',
  'NetVips',
  'PDFsharp',
  'itext',
  'itext7',
  'PuppeteerSharp',
  // Published as `PdfPig`; UglyToad.PdfPig is only its namespace.
  'PdfPig',
  // The renderer the page drawing is timed against (#994), and the visual tests' independent reference.
  'PDFiumCore',
];

/** Whether a package id belongs to a comparison library. */
export function isComparisonLibrary(id) {
  const lower = id.toLowerCase();
  return COMPARISON_LIBRARIES.some((family) => {
    const name = family.toLowerCase();
    return lower === name || lower.startsWith(`${name}.`) || lower.startsWith(`${name}-`);
  });
}

/**
 * One line per dependency of a package on a comparison library. Empty when there is none.
 *
 * @param {Map<string, string>} packages package file name → the text of its .nuspec
 * @returns {string[]}
 */
export function comparisonDependencies(packages) {
  const problems = [];
  for (const [name, nuspec] of packages) {
    for (const match of nuspec.matchAll(/<dependency\s+id="([^"]+)"/g)) {
      if (isComparisonLibrary(match[1])) problems.push(`${name} depends on ${match[1]}`);
    }
  }
  return problems;
}

/** The .nuspec text of a .nupkg. */
export function nuspecOf(buffer) {
  const entries = zipEntries(buffer);
  const name = [...entries.keys()].find((entry) => !entry.includes('/') && entry.endsWith('.nuspec'));
  if (!name) throw new Error('no .nuspec at the root of the package');
  return zipRead(buffer, entries.get(name)).toString('utf8');
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  const folder = process.argv[2];
  if (!folder) {
    console.error('usage: node scripts/comparison-libraries.mjs <folder of .nupkg>');
    process.exit(2);
  }
  const files = readdirSync(folder).filter((f) => f.endsWith('.nupkg') && !f.endsWith('.symbols.nupkg'));
  if (files.length === 0) {
    console.error(`FAIL no .nupkg in ${folder}: nothing was checked`);
    process.exit(1);
  }
  const problems = comparisonDependencies(new Map(files.map((f) => [f, nuspecOf(readFileSync(join(folder, f)))])));
  for (const p of problems) console.log(`  ${p}`);
  console.log(problems.length === 0 ? `ok (${files.length} packages)` : `FAIL ${problems.length} dependency(ies) on a comparison library`);
  process.exit(problems.length === 0 ? 0 : 1);
}
