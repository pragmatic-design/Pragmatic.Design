#!/usr/bin/env node
/**
 * pdf-cmap-tables — writes the predefined CMaps text extraction and rendering decode composite fonts with
 * (ISO 32000-1 §9.7.5.2, Table 118), and the CID to Unicode table of each Adobe character collection
 * (§9.10.2), as compact compressed resources under Pragmatic.Pdf/Extraction/CMaps/.
 *
 *   node scripts/pdf-cmap-tables.mjs
 *
 * The source is Adobe's cmap-resources at a pinned commit (BSD 3-Clause, recorded in the package's
 * THIRD-PARTY-NOTICES.md). Each CMap is reduced to what decoding reads, its codespace ranges, its code
 * to CID mappings as maximal runs, its writing mode and the CMap it uses, then deflated. The CID to
 * Unicode tables have no CMap of their own upstream: each comes from the collection's cid2code.txt,
 * a CID standing for several code points taking the one a reader expects (see preferred()).
 *
 * Resource format, every number an unsigned LEB128 unless said otherwise, the whole raw-deflated:
 *   byte version (1), byte writing mode, name length + ASCII name of the CMap used (0: none),
 *   codespace count, each: byte length, low, high,
 *   run count, each: low - end of the previous run, high - low, zigzag(value - previous value).
 */
import { mkdirSync, writeFileSync } from 'node:fs';
import { deflateRawSync } from 'node:zlib';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

// adobe-type-tools/cmap-resources master on 2026-12-31.
const SOURCE = 'https://raw.githubusercontent.com/adobe-type-tools/cmap-resources/f5cf3bca7fdfeaceb77aa82847e974f2306c20b4/';
const OUTPUT = join(dirname(fileURLToPath(import.meta.url)), '..', 'Pragmatic.Documents', 'src', 'Pragmatic.Pdf', 'Extraction', 'CMaps');

const COLLECTIONS = {
  GB1: { folder: 'Adobe-GB1-6', unicode: 'UniGB-UTF32' },
  CNS1: { folder: 'Adobe-CNS1-7', unicode: 'UniCNS-UTF32' },
  Japan1: { folder: 'Adobe-Japan1-7', unicode: 'UniJIS-UTF32' },
  Korea1: { folder: 'Adobe-Korea1-2', unicode: 'UniKS-UTF32' },
  KR: { folder: 'Adobe-KR-9', unicode: 'UniAKR-UTF32' },
};

// ISO 32000-1 Table 118, less Identity-H and Identity-V, which the reader builds itself.
export const PREDEFINED = {
  GB1: ['GB-EUC-H', 'GB-EUC-V', 'GBpc-EUC-H', 'GBpc-EUC-V', 'GBK-EUC-H', 'GBK-EUC-V', 'GBKp-EUC-H', 'GBKp-EUC-V',
    'GBK2K-H', 'GBK2K-V', 'UniGB-UCS2-H', 'UniGB-UCS2-V', 'UniGB-UTF16-H', 'UniGB-UTF16-V'],
  CNS1: ['B5pc-H', 'B5pc-V', 'HKscs-B5-H', 'HKscs-B5-V', 'ETen-B5-H', 'ETen-B5-V', 'ETenms-B5-H', 'ETenms-B5-V',
    'CNS-EUC-H', 'CNS-EUC-V', 'UniCNS-UCS2-H', 'UniCNS-UCS2-V', 'UniCNS-UTF16-H', 'UniCNS-UTF16-V'],
  Japan1: ['83pv-RKSJ-H', '90ms-RKSJ-H', '90ms-RKSJ-V', '90msp-RKSJ-H', '90msp-RKSJ-V', '90pv-RKSJ-H', 'Add-RKSJ-H',
    'Add-RKSJ-V', 'EUC-H', 'EUC-V', 'Ext-RKSJ-H', 'Ext-RKSJ-V', 'H', 'V', 'UniJIS-UCS2-H', 'UniJIS-UCS2-V',
    'UniJIS-UCS2-HW-H', 'UniJIS-UCS2-HW-V', 'UniJIS-UTF16-H', 'UniJIS-UTF16-V'],
  Korea1: ['KSC-EUC-H', 'KSC-EUC-V', 'KSCms-UHC-H', 'KSCms-UHC-V', 'KSCms-UHC-HW-H', 'KSCms-UHC-HW-V', 'KSCpc-EUC-H',
    'UniKS-UCS2-H', 'UniKS-UCS2-V', 'UniKS-UTF16-H', 'UniKS-UTF16-V'],
};

async function text(url) {
  const response = await fetch(url);
  if (!response.ok)
    throw new Error(`${url}: ${response.status}`);
  return response.text();
}

const hex = (s) => parseInt(s, 16);

/** The parts of a CMap file decoding reads; later mappings of a code replace earlier ones, as a reader applies them. */
export function parseCMap(source) {
  const body = source.replace(/%[^\n\r]*/g, '');
  const cmap = { vertical: /\/WMode\s+1\s+def/.test(body), uses: null, codespaces: [], map: new Map() };
  const uses = /\/([^\s/]+)\s+usecmap/.exec(body);
  if (uses)
    cmap.uses = uses[1];
  for (const block of body.matchAll(/begincodespacerange([\s\S]*?)endcodespacerange/g)) {
    for (const m of block[1].matchAll(/<([0-9a-fA-F]+)>\s*<([0-9a-fA-F]+)>/g))
      cmap.codespaces.push({ bytes: m[1].length / 2, low: hex(m[1]), high: hex(m[2]) });
  }
  for (const block of body.matchAll(/begincidrange([\s\S]*?)endcidrange/g)) {
    for (const m of block[1].matchAll(/<([0-9a-fA-F]+)>\s*<([0-9a-fA-F]+)>\s*(\d+)/g)) {
      const low = hex(m[1]);
      const high = hex(m[2]);
      const cid = Number(m[3]);
      for (let code = low; code <= high; code++)
        cmap.map.set(code, cid + code - low);
    }
  }
  for (const block of body.matchAll(/begincidchar([\s\S]*?)endcidchar/g)) {
    for (const m of block[1].matchAll(/<([0-9a-fA-F]+)>\s*(\d+)/g))
      cmap.map.set(hex(m[1]), Number(m[2]));
  }
  return cmap;
}

/** A map from key to value as maximal runs of consecutive keys with consecutive values. */
export function runs(map) {
  const keys = [...map.keys()].sort((a, b) => a - b);
  const result = [];
  for (const key of keys) {
    const value = map.get(key);
    const last = result.at(-1);
    if (last && key === last.high + 1 && value === last.value + (key - last.low))
      last.high = key;
    else
      result.push({ low: key, high: key, value });
  }
  return result;
}

/**
 * Of the code points one CID stands for, the one text should carry: a plain character before a
 * no-break space, a modifier letter or combining mark, a radical, a compatibility ideograph or a
 * vertical presentation form of the same glyph; then the lowest. cid2code.txt lists them in no
 * order a reader can rely on (CID 1 of Adobe-Japan1 is "00a0,0020").
 */
export function preferred(codepoints) {
  const rank = (c) =>
    c === 0xa0 || (c >= 0x2b0 && c <= 0x36f) || (c >= 0x2e80 && c <= 0x2fdf) || (c >= 0xf900 && c <= 0xfaff)
      || (c >= 0x2f800 && c <= 0x2fa1f) || (c >= 0xfe10 && c <= 0xfe1f) || (c >= 0xfe30 && c <= 0xfe4f) ? 1 : 0;
  return [...codepoints].sort((a, b) => rank(a) - rank(b) || a - b)[0];
}

/**
 * The collection's CID to Unicode map from its cid2code.txt: the code points of the collection's
 * main UTF-32 column, or, for a CID that column leaves out (the proportional Latin of Adobe-Japan1,
 * which only the half-width CMap reaches), those of its other UTF-32 and UCS-2 columns, in the
 * table's order. A value marked "v" names the character whose vertical glyph the CID is, and text
 * carries that character (CID 7887 of Adobe-Japan1, "0000fe11,00003001v", reads as U+3001).
 */
export function cidToUnicode(table, mainColumn) {
  const lines = table.split(/\r?\n/);
  const header = lines.find((line) => line.startsWith('CID\t'))?.split('\t');
  if (!header || !header.includes(mainColumn))
    throw new Error(`cid2code.txt has no ${mainColumn} column`);
  const columns = [header.indexOf(mainColumn),
    ...header.map((name, i) => (/-(UTF32|UCS2(-HW)?)$/.test(name) && name !== mainColumn ? i : -1)).filter((i) => i >= 0)];
  const map = new Map();
  for (const line of lines) {
    if (!/^\d/.test(line))
      continue;
    const fields = line.split('\t');
    for (const column of columns) {
      const values = (fields[column] ?? '*').split(',').filter((v) => v !== '*').map((v) => hex(v.replace(/v$/, '')));
      if (values.length > 0) {
        map.set(Number(fields[0]), preferred(values));
        break;
      }
    }
  }
  return map;
}

function varint(out, value) {
  if (value < 0 || !Number.isSafeInteger(value))
    throw new Error(`not an unsigned integer: ${value}`);
  do {
    let byte = value % 128;
    value = Math.floor(value / 128);
    if (value > 0)
      byte |= 0x80;
    out.push(byte);
  } while (value > 0);
}

const zigzag = (value) => (value >= 0 ? value * 2 : -value * 2 - 1);

/** The resource bytes, before deflating. */
export function encode({ vertical = false, uses = null, codespaces = [], map }) {
  const out = [1, vertical ? 1 : 0];
  varint(out, uses ? uses.length : 0);
  for (const ch of uses ?? '')
    out.push(ch.charCodeAt(0));
  varint(out, codespaces.length);
  for (const { bytes, low, high } of codespaces) {
    out.push(bytes);
    varint(out, low);
    varint(out, high);
  }
  const list = runs(map);
  varint(out, list.length);
  let end = -1;
  let previous = 0;
  for (const { low, high, value } of list) {
    varint(out, low - end - 1);
    varint(out, high - low);
    varint(out, zigzag(value - previous));
    end = high;
    previous = value;
  }
  return Buffer.from(out);
}

function write(name, bytes) {
  const compressed = deflateRawSync(bytes, { level: 9 });
  writeFileSync(join(OUTPUT, `${name}.bin`), compressed);
  return compressed.length;
}

async function main() {
  mkdirSync(OUTPUT, { recursive: true });
  let total = 0;
  let count = 0;
  for (const [collection, names] of Object.entries(PREDEFINED)) {
    const pending = [...names];
    const done = new Set();
    while (pending.length > 0) {
      const name = pending.shift();
      if (done.has(name))
        continue;
      done.add(name);
      const cmap = parseCMap(await text(`${SOURCE}${COLLECTIONS[collection].folder}/CMap/${name}`));
      if (cmap.uses && !cmap.uses.startsWith('Identity'))
        pending.push(cmap.uses);
      total += write(name, encode(cmap));
      count++;
    }
  }
  for (const [collection, { folder, unicode }] of Object.entries(COLLECTIONS)) {
    const map = cidToUnicode(await text(`${SOURCE}${folder}/cid2code.txt`), unicode);
    total += write(`Adobe-${collection}-Unicode`, encode({ map }));
    count++;
  }
  console.log(`${count} tables, ${total} bytes compressed, written to ${OUTPUT}`);
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1])
  await main();
