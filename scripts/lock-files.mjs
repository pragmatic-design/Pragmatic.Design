/**
 * NuGet lock files: every project CI restores carries one, and every restore in CI is locked to it.
 *
 * Central package management fixes the versions a project asks for, not what a restore brings back: a package
 * re-published under the same version, or a transitive version resolved differently, restores something else
 * with no change in the repository. A `packages.lock.json` records each package's content hash, and a locked
 * restore fails when what it would resolve differs from it.
 *
 * Two halves, both needed. `Directory.Build.props` turns the lock files on everywhere and turns locked mode on
 * when `CI` is true (GitHub Actions sets it), which reaches the restores that `dotnet build` and `dotnet test`
 * run on their own. The workflows' explicit `dotnet restore` lines say `--locked-mode` as well, so the step that
 * restores reads as locked where it is written.
 *
 * The SDK was part of what a lock file recorded. It adds `Microsoft.NET.ILLink.Tasks` to the trimmable projects at
 * the version of the runtime it bundles: SDK 10.0.303 writes 10.0.11, 10.0.402 writes 10.0.13. Any restore by a newer
 * SDK rewrote every lock file, and an IDE that runs one in the background did it with nobody asking (#301). So
 * `Directory.Build.targets` pins that version, and the lock files no longer depend on the SDK that restores them.
 * The pin moves with the SDK in `global.json`. When that exact SDK is installed, as it always is in CI, the check
 * compares the two, and every lock file has to resolve the pinned version.
 *
 * The pin is per target framework, and every framework the lock files resolve ILLink.Tasks for needs one. Only
 * net10.0 was pinned at first: a runner image that carried SDK 11.0.101 next to the 11.0.100 CI installs resolved
 * net11.0 to 11.0.1, and the locked restore of the 1.0.0-alpha.7 release failed.
 *
 * `setup-dotnet` installs the exact SDK version unless `rollForward` starts with `latest`, which it turns into "the
 * newest 10.0" and friends. `rollForward: feature` keeps CI exact and still lets a clone build with any newer 10.0
 * SDK; `patch` used to be required, and stopped every contributor whose SDK was of a newer feature band.
 *
 * Regenerate after changing a package, or the SDK in `global.json`:
 * `dotnet restore Pragmatic.Design.slnx --force-evaluate`.
 */

/**
 * What is missing: a project in the solution with no lock file beside it, a lock file whose project is not in
 * the solution, a `dotnet restore` in a workflow without `--locked-mode`, and either property absent from the
 * build props. Empty when everything CI restores is locked.
 *
 * @param {{
 *   projects: string[],
 *   lockFiles: string[],
 *   workflows: { path: string, text: string }[],
 *   buildProps: string,
 *   buildTargets: string,
 *   globalJson: string,
 *   bundledILLink: Map<string, string> | null,
 *   ilLinkVersions: Map<string, Map<string, number>>,
 * }} input paths with forward slashes, relative to the repository root; `bundledILLink` is the ILLink.Tasks
 *   version the SDK named in `global.json` bundles, per target framework, null when that SDK is not installed;
 *   `ilLinkVersions` counts, per target framework, the lock files per ILLink.Tasks version they resolve
 * @returns {string[]}
 */
export function lockFileProblems({
  projects, lockFiles, workflows, buildProps, buildTargets, globalJson, bundledILLink, ilLinkVersions,
}) {
  const problems = [];
  const dir = (path) => path.slice(0, path.lastIndexOf('/'));
  const projectDirs = new Set(projects.map(dir));
  const lockDirs = new Set(lockFiles.map(dir));

  for (const project of projects)
    if (!lockDirs.has(dir(project))) problems.push(`${project} has no packages.lock.json`);

  for (const lockFile of lockFiles)
    if (!projectDirs.has(dir(lockFile))) problems.push(`${lockFile} belongs to no project in the solution`);

  for (const { path, text } of workflows) {
    text.split('\n').forEach((line, i) => {
      if (/\bdotnet\s+restore\b/.test(line) && !line.includes('--locked-mode'))
        problems.push(`${path}:${i + 1} restores without --locked-mode`);
    });
  }

  if (!/<RestorePackagesWithLockFile>\s*true\s*<\/RestorePackagesWithLockFile>/.test(buildProps))
    problems.push('Directory.Build.props does not set RestorePackagesWithLockFile');
  if (!/<RestoreLockedMode\s+Condition="'\$\(CI\)'\s*==\s*'true'">\s*true\s*<\/RestoreLockedMode>/.test(buildProps))
    problems.push("Directory.Build.props does not set RestoreLockedMode when '$(CI)' is true");

  // Required in so many words: an absent policy leaves the reader to know the SDK's default.
  const sdk = JSON.parse(globalJson).sdk;
  const rollForward = sdk?.rollForward;
  if (rollForward === undefined)
    problems.push("global.json names no rollForward: say 'feature', so CI installs the SDK that wrote the lock files and a newer local one still builds");
  else if (rollForward.startsWith('latest'))
    problems.push(`global.json rolls forward to '${rollForward}': setup-dotnet would install the newest SDK instead of ${sdk.version}, and every locked restore in CI would fail`);
  else if (rollForward === 'minor' || rollForward === 'major')
    problems.push(`global.json rolls forward to '${rollForward}': a build could run on an SDK outside ${sdk.version.split('.').slice(0, 2).join('.')}, which no lock file was written by`);

  const pins = pinnedILLinkVersions(buildTargets);
  for (const [framework, versions] of ilLinkVersions) {
    if (versions.size > 1) {
      const counts = [...versions].map(([version, n]) => `${version} in ${n}`).join(', ');
      problems.push(`the lock files resolve Microsoft.NET.ILLink.Tasks on ${framework} at more than one version (${counts}): written by different SDKs`);
    }

    const pinned = pins.get(framework);
    if (pinned === undefined) {
      problems.push(`Directory.Build.targets does not pin Microsoft.NET.ILLink.Tasks on ${framework}: the lock files would record whichever SDK restored last`);
      continue;
    }

    if (versions.size === 1) {
      const [resolved] = versions.keys();
      if (resolved !== pinned)
        problems.push(`the lock files resolve Microsoft.NET.ILLink.Tasks ${resolved} on ${framework}, but Directory.Build.targets pins ${pinned}: regenerate them`);
    }
  }

  for (const [framework, pinned] of pins) {
    const bundled = bundledILLink?.get(framework);
    if (bundled !== undefined && bundled !== pinned)
      problems.push(`Directory.Build.targets pins Microsoft.NET.ILLink.Tasks ${pinned} on ${framework}, but SDK ${sdk.version} in global.json bundles ${bundled}: move the pin with the SDK`);
  }

  return problems;
}

/**
 * The versions `Directory.Build.targets` pins for `Microsoft.NET.ILLink.Tasks`, by target framework.
 *
 * @param {string} buildTargets the file's text
 * @returns {Map<string, string>}
 */
export function pinnedILLinkVersions(buildTargets) {
  const pins = new Map();
  const pattern = /<KnownILLinkPack\s+Condition="[^"]*Microsoft\.NET\.ILLink\.Tasks[^"]*'(net\d+\.\d+)'[^"]*">\s*<ILLinkPackVersion>([^<]+)<\/ILLinkPackVersion>/g;
  for (const [, framework, version] of buildTargets.matchAll(pattern)) pins.set(framework, version.trim());
  return pins;
}

/**
 * The `Microsoft.NET.ILLink.Tasks` versions an SDK bundles, by target framework, from its
 * `Microsoft.NETCoreSdk.BundledVersions.props`.
 *
 * @param {string} bundledVersionsProps the file's text
 * @returns {Map<string, string>}
 */
export function bundledILLinkVersions(bundledVersionsProps) {
  const bundled = new Map();
  for (const [item] of bundledVersionsProps.matchAll(/<KnownILLinkPack\b[^>]*\/>/g)) {
    const framework = item.match(/TargetFramework="([^"]+)"/);
    const version = item.match(/ILLinkPackVersion="([^"]+)"/);
    if (framework && version) bundled.set(framework[1], version[1]);
  }
  return bundled;
}

/**
 * The versions of `Microsoft.NET.ILLink.Tasks` a lock file resolves, by target framework: empty when the project
 * does not reference it. A runtime-specific target (`net10.0/win-x64`) counts under its framework.
 *
 * @param {string} lockFile the file's text
 * @returns {Map<string, string>}
 */
export function ilLinkVersions(lockFile) {
  const versions = new Map();
  for (const [target, packages] of Object.entries(JSON.parse(lockFile).dependencies ?? {})) {
    const resolved = packages['Microsoft.NET.ILLink.Tasks']?.resolved;
    if (resolved) versions.set(target.split('/')[0], resolved);
  }
  return versions;
}

/**
 * The projects a `.slnx` lists, as written in it with forward slashes.
 *
 * @param {string} slnx
 * @returns {string[]}
 */
export function solutionProjects(slnx) {
  return [...slnx.matchAll(/<Project\s+Path="([^"]+\.csproj)"/g)].map((m) => m[1].replaceAll('\\', '/'));
}
