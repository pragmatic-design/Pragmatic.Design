#!/usr/bin/env node
// Downloads the JPEG 2000 conformance files of ITU-T T.803, class 1 (the codestreams of profiles 0 and 1 and their
// reference decodes in PGX), from openjpeg-data at a pinned commit, into a folder outside the repository. They are not
// committed: their licence does not say they may be redistributed. The managed decoder is then checked against them by
//
//     node scripts/jpeg2000-conformance/fetch.mjs <folder>
//     dotnet run -c Release --project Pragmatic.Imaging/benchmarks/Pragmatic.Imaging.Benchmarks -- jpeg2000-conformance <folder>
//
// which prints a line per codestream and exits non-zero when one is outside the tolerances. This is a manual check: the
// gate never reaches the network.

import { mkdir, writeFile } from 'node:fs/promises';
import path from 'node:path';

const COMMIT = '39524bd3a601d90ed8e0177559400d23945f96a9';
const BASE = `https://raw.githubusercontent.com/uclouvain/openjpeg-data/${COMMIT}`;

// Components per codestream, as OpenJPEG 2.5.4's tests/conformance/CMakeLists.txt lists them (CP0_nbC_list, CP1_nbC_list).
const PROFILES = { 0: [1, 1, 1, 3, 4, 4, 3, 3, 1, 3, 1, 1, 4, 3, 1, 1], 1: [1, 3, 4, 1, 3, 3, 2] };

function files() {
    const list = [];
    for (const [profile, counts] of Object.entries(PROFILES)) {
        counts.forEach((count, i) => {
            const number = String(i + 1).padStart(2, '0');
            list.push(`input/conformance/p${profile}_${number}.j2k`);
            for (let c = 0; c < count; c++)
                list.push(`baseline/conformance/c1p${profile}_${number}_${c}.pgx`);
        });
    }
    return list;
}

async function main() {
    const folder = process.argv[2];
    if (!folder) {
        console.error('usage: node scripts/jpeg2000-conformance/fetch.mjs <folder>');
        process.exit(2);
    }
    const target = path.resolve(folder);
    const relative = path.relative(process.cwd(), target);
    if (relative === '' || (!relative.startsWith('..') && !path.isAbsolute(relative))) {
        console.error(`${target} is inside the working directory: the files are not to be committed, so they go elsewhere.`);
        process.exit(2);
    }
    await mkdir(target, { recursive: true });
    for (const file of files()) {
        const response = await fetch(`${BASE}/${file}`);
        if (!response.ok)
            throw new Error(`${file}: HTTP ${response.status}`);
        await writeFile(path.join(target, path.basename(file)), Buffer.from(await response.arrayBuffer()));
        console.log(`fetched ${file}`);
    }
    await writeFile(path.join(target, 'provenance.json'), JSON.stringify({
        source: 'https://github.com/uclouvain/openjpeg-data',
        commit: COMMIT,
        what: 'ITU-T T.803 conformance codestreams p0_01-p0_16 and p1_01-p1_07 with their class 1 reference decodes',
        fetched: new Date().toISOString(),
    }, null, 2) + '\n');
}

await main();
