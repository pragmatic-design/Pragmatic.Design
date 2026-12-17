#!/usr/bin/env node
/**
 * skills-version — the agent skills name one package version, and move to a new one in one command (#218).
 *
 * The skills under marketplace/ reference the packages they teach by version: `PackageReference` lines, a
 * `<PragmaticVersion>`, and the version named in prose. After a release they all move together, and the
 * plugin's own version moves with them, in plugin.json and marketplace.json at once: an installed copy of
 * the skills updates only when that number changes. The plugin's description, its README and the consumer hub
 * also say which release the skills describe; that sentence is a version too, checked and moved with the rest.
 *
 *   node scripts/skills-version.mjs check            exit 1 when the skills name more than one package
 *                                                    version, or the two manifests disagree (the full tier)
 *   node scripts/skills-version.mjs set <version>    after `nuget-v<version>` is tagged: every occurrence of
 *                                                    the current version under marketplace/ becomes <version>,
 *                                                    and the plugin's patch version goes up in both manifests
 *
 * `set` refuses a version with no `nuget-v` tag in the local repository, so the skills never point an agent at
 * packages that were not released. It also refuses while the skills or the published docs still say something is
 * not in the current version ("not in 1.0.0-alpha.3", "new after alpha.3"): moved, the note would say it of the
 * release that ships it. The notes go first, by hand. The tags are local knowledge: CI checks out without them, which is why
 * `check` does not compare against them.
 */
import { execFileSync } from 'node:child_process';
import { existsSync, readdirSync, readFileSync, statSync, writeFileSync } from 'node:fs';
import { join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = fileURLToPath(new URL('..', import.meta.url));
const MARKETPLACE = 'marketplace';

export const MANIFESTS = {
  plugin: 'marketplace/plugins/pragmatic-design/.claude-plugin/plugin.json',
  marketplace: 'marketplace/.claude-plugin/marketplace.json',
};

/** Where the skills name a package version: a Pragmatic package reference, or the version property. */
const VERSION_SITES = [
  /Include="Pragmatic\.[\w.]+"\s+Version="([^"]+)"/g,
  /<PragmaticVersion>([^<]+)<\/PragmaticVersion>/g,
];

/**
 * Where the skills say which release they describe, for a reader who would otherwise have to infer it from the
 * package references: the plugin's description, its README, the consumer hub. Read in the manifests too.
 */
const RELEASE_STAMP = /\bdescribes? the Pragmatic\.Design (\d+\.\d+\.\d+(?:-[0-9A-Za-z]+(?:\.[0-9A-Za-z]+)*)?) packages\b/gi;

const MANIFEST_VERSION = /("version":\s*")([^"]+)(")/;

/** Each package version the skills name, with the files that name it. */
export function packageVersions(files) {
  const versions = new Map();
  const add = (version, path) => {
    const paths = versions.get(version) ?? new Set();
    paths.add(path);
    versions.set(version, paths);
  };
  for (const [path, text] of files) {
    for (const m of text.matchAll(RELEASE_STAMP)) add(m[1], path);
    if (Object.values(MANIFESTS).includes(path)) continue;
    for (const site of VERSION_SITES) {
      for (const m of text.matchAll(site)) {
        // `$(PragmaticVersion)` refers to the version set once in the scaffold; it is not a second one.
        if (m[1].startsWith('$(')) continue;
        add(m[1], path);
      }
    }
  }
  return versions;
}

function manifestVersion(files, key) {
  return MANIFEST_VERSION.exec(files.get(MANIFESTS[key]) ?? '')?.[2] ?? null;
}

/** What is wrong with the skills' versions: empty when they name one package version and the manifests agree. */
export function versionProblems(files) {
  const problems = [];

  const versions = packageVersions(files);
  if (versions.size > 1) {
    const lines = [...versions].map(([v, paths]) => `    ${v}: ${[...paths].sort().join(', ')}`);
    problems.push(`the skills name more than one package version:\n${lines.join('\n')}`);
  }

  const plugin = manifestVersion(files, 'plugin');
  const marketplace = manifestVersion(files, 'marketplace');
  if (plugin !== marketplace)
    problems.push(`the plugin version differs between ${MANIFESTS.plugin} (${plugin}) and ${MANIFESTS.marketplace} (${marketplace})`);

  if (![...(files.get(MANIFESTS.plugin) ?? '').matchAll(RELEASE_STAMP)].length)
    problems.push(`${MANIFESTS.plugin} does not say which release the skills describe ("Describes the Pragmatic.Design <version> packages")`);

  return problems;
}

const escapeRegExp = (text) => text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');

/**
 * Where the skills say something is not in `version` yet, as `path:line: text`.
 *
 * Before a release those notes are true ("the engine (not in 1.0.0-alpha.3)"). Moved by `set` they would say the
 * same of the release that ships it, so `set` refuses while any is left, and `check` does not look for them.
 */
export function unreleasedNotes(files, version) {
  const full = escapeRegExp(version);
  const short = escapeRegExp(version.replace(/^\d+\.\d+\.\d+-/, ''));
  // `\s+` before the version and not a space: prose wraps, and "(not in" may end a line the version starts.
  // The version may sit in backticks, as the docs write it everywhere else.
  const notes = [
    new RegExp(`\\b(?:not|neither|none)\\b[^\\n]{0,80}?\\bin\\s+\`?${full}\\b`, 'gi'),
    new RegExp(`\\bafter\\s+\`?(?:${full}|${short})\\b`, 'gi'),
  ];

  const found = [];
  for (const [path, text] of files) {
    if (Object.values(MANIFESTS).includes(path)) continue;
    const lines = text.split(/\r?\n/);
    const starts = new Set();
    for (const note of notes)
      for (const m of text.matchAll(note)) starts.add(text.slice(0, m.index).split('\n').length);
    for (const line of [...starts].sort((a, b) => a - b))
      found.push(`    ${path}:${line}: ${lines[line - 1].trim()}`);
  }
  return found;
}

/** `1.2.3` → `1.2.4`. */
export function nextPatch(version) {
  const m = /^(\d+)\.(\d+)\.(\d+)$/.exec(version);
  if (!m) throw new Error(`the plugin version '${version}' is not major.minor.patch`);
  return `${m[1]}.${m[2]}.${Number(m[3]) + 1}`;
}

/**
 * The files `set` rewrites, as a map of path to new text, with the version moved from and the plugin version
 * moved. Throws when the version was never tagged, or when the skills do not start from one version.
 */
export function setVersion(files, version, { tagExists, documents = new Map() }) {
  if (!tagExists(`nuget-v${version}`))
    throw new Error(`no tag nuget-v${version}: release the packages first, then move the skills to them`);

  const problems = versionProblems(files);
  if (problems.length > 0) throw new Error(`the skills must name one version before they move:\n${problems.join('\n')}`);

  const versions = [...packageVersions(files).keys()];
  if (versions.length === 0) throw new Error('the skills name no package version');
  const [from] = versions;

  // The documentation the site publishes says the same kind of thing; it is read for the notes, never rewritten.
  const notes = from === version ? [] : unreleasedNotes(new Map([...files, ...documents]), from);
  if (notes.length > 0)
    throw new Error(
      `the skills still say something is not in ${from}, which the move to ${version} would make false. ` +
      `Remove each note (what it describes ships with ${version}), then run set again:\n${notes.join('\n')}`);

  const changed = new Map();
  if (from !== version) {
    for (const [path, text] of files) {
      if (Object.values(MANIFESTS).includes(path) || !text.includes(from)) continue;
      changed.set(path, text.replaceAll(from, version));
    }
  }

  // The manifests name the release in their descriptions; their own "version" is the plugin's, never a package's.
  const pluginFrom = manifestVersion(files, 'plugin');
  const pluginTo = nextPatch(pluginFrom);
  for (const key of Object.keys(MANIFESTS))
    changed.set(MANIFESTS[key], files.get(MANIFESTS[key]).replaceAll(from, version).replace(MANIFEST_VERSION, `$1${pluginTo}$3`));

  return { changed, from, plugin: { from: pluginFrom, to: pluginTo } };
}

/** Every text file under marketplace/, by path relative to the repository root ('/'-separated). */
function readMarketplace(root) {
  const files = new Map();
  const walk = (dir) => {
    for (const name of readdirSync(dir)) {
      const full = join(dir, name);
      if (statSync(full).isDirectory()) walk(full);
      else if (/\.(md|json)$/.test(name)) files.set(relative(root, full).replaceAll('\\', '/'), readFileSync(full, 'utf8'));
    }
  };
  walk(join(root, MARKETPLACE));
  return files;
}

/**
 * The documentation the site publishes: the root README, the repository's docs/, each module's README and docs/, and
 * the site's hand-written pages. The site's `modules/` and `guides/` are copies of docs already read, so they stay out.
 */
export function readDocuments(root) {
  const files = new Map();
  const add = (full) => files.set(relative(root, full).replaceAll('\\', '/'), readFileSync(full, 'utf8'));
  const walk = (dir) => {
    for (const name of readdirSync(dir)) {
      const full = join(dir, name);
      if (statSync(full).isDirectory()) walk(full);
      else if (name.endsWith('.md')) add(full);
    }
  };
  for (const path of ['README.md', 'site/docs/public/llms.txt']) if (existsSync(join(root, path))) add(join(root, path));
  for (const section of ['getting-started', 'reference', 'source-generator']) {
    const dir = join(root, 'site', 'docs', 'src', 'content', 'docs', section);
    if (existsSync(dir)) walk(dir);
  }
  for (const name of readdirSync(root)) {
    if (name === 'docs') walk(join(root, name));
    else if (name.startsWith('Pragmatic.') && statSync(join(root, name)).isDirectory()) {
      const readme = join(root, name, 'README.md');
      const docs = join(root, name, 'docs');
      if (existsSync(readme)) files.set(relative(root, readme).replaceAll('\\', '/'), readFileSync(readme, 'utf8'));
      if (existsSync(docs)) walk(docs);
    }
  }
  return files;
}

function tagExists(tag) {
  return execFileSync('git', ['-C', ROOT, 'tag', '-l', tag], { encoding: 'utf8' }).trim() === tag;
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  const [command, version] = process.argv.slice(2);
  const files = readMarketplace(ROOT);

  if (command === 'check') {
    const problems = versionProblems(files);
    if (problems.length === 0) {
      const [only] = packageVersions(files).keys();
      console.log(`skills name one package version (${only ?? 'none'}), plugin ${manifestVersion(files, 'plugin')} in both manifests`);
      process.exit(0);
    }
    for (const p of problems) console.log(`  ${p}`);
    process.exit(1);
  }

  if (command === 'set' && version) {
    try {
      const { changed, from, plugin } = setVersion(files, version, { tagExists, documents: readDocuments(ROOT) });
      for (const [path, text] of changed) writeFileSync(join(ROOT, path), text);
      console.log(`${from} → ${version} in ${changed.size - 2} file(s); plugin ${plugin.from} → ${plugin.to} in both manifests`);
      process.exit(0);
    } catch (e) {
      console.error(e.message);
      process.exit(1);
    }
  }

  console.error('usage: node scripts/skills-version.mjs check | set <version>');
  process.exit(2);
}
