#!/usr/bin/env node
/**
 * The manual checks of Pragmatic.Pdf on a public corpus, the PDF files of pdf.js's test suite at a pinned tag. By default
 * the rasterizer (#994): pages drawn by MuPDF and by Pragmatic.Pdf, and a report of the pages below the stated SSIM, worst
 * first. With --text the text extraction (#998): each page's text read by MuPDF, by Pragmatic.Pdf and by PdfPig, and a
 * report of how alike they are, the pages furthest from MuPDF first.
 *
 *   node scripts/pdf-corpus.mjs <work folder> [--pages N] [--text]     N pages a file at most, 2 by default
 *
 * Needs git, Docker and the .NET SDK. Nothing it fetches is committed, and nothing runs it in CI: the files come under
 * the licence of each, which the corpus records file by file, and the report is read by hand and its worst pages, with
 * their cause, go in the pull request that changes the rasterizer. The references CI checks are the repository's own
 * documents (scripts/visual-references.py mupdf-pages).
 */
import { spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, readdirSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const CORPUS = 'https://github.com/mozilla/pdf.js';
// The latest release when the check was written (commit 7e5b36c2d572ba82e1e3adeb1c266f0052746c73).
const CORPUS_TAG = 'v5.7.284';
const IMAGE = 'python:3.12-slim';
const PACKAGE = 'pymupdf==2.3';
const DPI = 72;

const DRAW = `
import json
import sys
from pathlib import Path

import pymupdf

pdfs, drawn, limit = Path('/pdfs'), Path('/drawn'), int(sys.argv[1])
pages, skipped = {}, {}
for pdf in sorted(pdfs.glob('*.pdf')):
    try:
        document = pymupdf.open(pdf)
        if document.needs_pass:
            skipped[pdf.name] = 'needs a password'
            continue
        done = []
        for number in range(1, min(limit, document.page_count) + 1):
            document[number - 1].get_pixmap(dpi=${DPI}, alpha=False, annots=False).save(drawn / f'{pdf.stem}-page-{number}.png')
            done.append(number)
        if done:
            pages[pdf.name] = done
    except Exception as error:
        skipped[pdf.name] = f'{type(error).__name__}: {error}'
tools = f'PyMuPDF {pymupdf.__version__} (MuPDF {pymupdf.mupdf_version}) in the Docker image ${IMAGE}'
(drawn / 'drawn.json').write_text(json.dumps({'dpi': ${DPI}, 'tools': tools, 'corpus': sys.argv[2], 'pages': pages, 'skipped': skipped}))
print(f'{sum(len(p) for p in pages.values())} pages of {len(pages)} files drawn; {len(skipped)} files MuPDF did not draw')
`;

// MuPDF's text of each page, annotations removed first: positioned extraction reads the page's content only.
const READ = `
import json
import sys
from pathlib import Path

import pymupdf

pdfs, read, limit = Path('/pdfs'), Path('/read'), int(sys.argv[1])
pages, skipped = {}, {}
for pdf in sorted(pdfs.glob('*.pdf')):
    try:
        document = pymupdf.open(pdf)
        if document.needs_pass:
            skipped[pdf.name] = 'needs a password'
            continue
        texts = []
        for number in range(min(limit, document.page_count)):
            page = document[number]
            widget = page.first_widget
            while widget:
                widget = page.delete_widget(widget)
            annot = page.first_annot
            while annot:
                annot = page.delete_annot(annot)
            texts.append(page.get_text())
        if texts:
            pages[pdf.name] = texts
    except Exception as error:
        skipped[pdf.name] = f'{type(error).__name__}: {error}'
tools = f'PyMuPDF {pymupdf.__version__} (MuPDF {pymupdf.mupdf_version}) in the Docker image ${IMAGE}'
(read / 'text.json').write_text(json.dumps({'tools': tools, 'corpus': sys.argv[2], 'pages': pages, 'skipped': skipped}))
print(f'{sum(len(p) for p in pages.values())} pages of {len(pages)} files read; {len(skipped)} files MuPDF did not read')
`;

function run(command, args, options = {}) {
  console.log(`> ${command} ${args.join(' ')}`);
  const result = spawnSync(command, args, { stdio: 'inherit', ...options });
  if (result.status !== 0) {
    console.error(`${command} exited ${result.status ?? result.error}`);
    process.exit(1);
  }
}

function main(argv) {
  const [folder, ...rest] = argv;
  if (!folder) {
    console.error('usage: node scripts/pdf-corpus.mjs <work folder> [--pages N] [--text]');
    process.exit(2);
  }
  const at = rest.indexOf('--pages');
  const limit = at >= 0 ? Number(rest[at + 1]) : 2;
  const textMode = rest.includes('--text');
  const work = resolve(folder);
  const checkout = join(work, 'pdf.js');
  const drawn = join(work, textMode ? 'read' : 'drawn');
  mkdirSync(drawn, { recursive: true });

  if (!existsSync(checkout)) {
    run('git', ['clone', '--depth', '1', '--branch', CORPUS_TAG, '--filter=blob:none', '--sparse', CORPUS, checkout]);
    run('git', ['-C', checkout, 'sparse-checkout', 'set', 'test/pdfs']);
  }
  const pdfs = join(checkout, 'test', 'pdfs');
  console.log(`${readdirSync(pdfs).filter((f) => f.endsWith('.pdf')).length} PDF files in ${CORPUS} at ${CORPUS_TAG}`);

  const script = textMode ? 'read.py' : 'draw.py';
  const mount = textMode ? '/read' : '/drawn';
  writeFileSync(join(work, script), textMode ? READ : DRAW, { encoding: 'ascii' });
  run('docker', ['run', '--rm', '-v', `${pdfs}:/pdfs:ro`, '-v', `${drawn}:${mount}`, '-v', `${work}:/work:ro`, IMAGE, 'sh', '-c',
    `pip install -q --root-user-action=ignore ${PACKAGE} && python -I /work/${script} ${limit} "${CORPUS} at ${CORPUS_TAG}"`]);

  const root = resolve(fileURLToPath(import.meta.url), '..', '..');
  const project = join(root, 'Pragmatic.Documents', 'benchmarks', 'Pragmatic.Pdf.Comparison.Benchmarks', 'Pragmatic.Pdf.Comparison.Benchmarks.csproj');
  run('dotnet', ['run', '-c', 'Release', '--project', project, '--', textMode ? 'text' : 'corpus', pdfs, drawn,
    join(work, textMode ? 'text-report.md' : 'report.md')]);
}

main(process.argv.slice(2));
