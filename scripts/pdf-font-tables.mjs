#!/usr/bin/env node
/**
 * Writes the font tables Pragmatic.Pdf's text extraction reads, from their published sources at pinned commits:
 *
 *   - the metrics of the 14 standard fonts, from Adobe's Core 14 AFM files (as PDFBox ships them), for a file that uses a
 *     standard font without /Widths: each glyph's advance, the ascender, descender and bounding box, and the built-in
 *     encoding of Symbol and ZapfDingbats;
 *   - the Adobe Glyph List and the ZapfDingbats glyph list, glyph names to Unicode.
 *
 *   node scripts/pdf-font-tables.mjs
 *
 * Needs the network. The output is committed; run this again only to move a pin. The licences of both sources are in
 * Pragmatic.Documents/src/Pragmatic.Pdf/THIRD-PARTY-NOTICES.md, and the Core 14 licence asks that the tables say they
 * were modified from the AFM files: the generated file says so.
 */
import { writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = fileURLToPath(new URL('..', import.meta.url));
const OUTPUT = join(ROOT, 'Pragmatic.Documents', 'src', 'Pragmatic.Pdf', 'Extraction', 'Tables');

// apache/pdfbox trunk on 2026-12-31.
const PDFBOX = 'https://raw.githubusercontent.com/apache/pdfbox/ede6ad6c0c72584dd83fe89fe7cff3d675642b57/pdfbox/src/main/resources/org/apache/pdfbox/resources/afm/';
// adobe-type-tools/agl-aglfn master on 2026-12-31.
const AGL = 'https://raw.githubusercontent.com/adobe-type-tools/agl-aglfn/4036a9ca80a62f64f9de4f7321a9a045ad0ecfd6/';
// fonttools/fonttools main on 2026-12-31: the 258 standard Macintosh glyph names of the TrueType 'post' table.
const MAC_ORDER = 'https://raw.githubusercontent.com/fonttools/fonttools/9d16e6f8b80128236203ac41b7e528cd135b2580/Lib/fontTools/ttLib/standardGlyphOrder.py';

export const STANDARD_FONTS = ['Courier', 'Courier-Bold', 'Courier-BoldOblique', 'Courier-Oblique', 'Helvetica',
  'Helvetica-Bold', 'Helvetica-BoldOblique', 'Helvetica-Oblique', 'Symbol', 'Times-Bold', 'Times-BoldItalic',
  'Times-Italic', 'Times-Roman', 'ZapfDingbats'];

async function text(url) {
  const response = await fetch(url);
  if (!response.ok)
    throw new Error(`${url}: ${response.status}`);
  return Buffer.from(await response.arrayBuffer()).toString('latin1');
}

/** The parts of an AFM file the tables keep: names, ascender, descender, bounding box, and each glyph's code, name and width. */
export function parseAfm(source) {
  const font = { glyphs: [], copyright: [] };
  for (const raw of source.split(/\r?\n/)) {
    const line = raw.trim();
    const [key, ...rest] = line.split(/\s+/);
    if (key === 'Comment' && /Copyright/i.test(line))
      font.copyright.push(rest.join(' '));
    else if (key === 'FontName')
      font.name = rest[0];
    else if (key === 'Ascender')
      font.ascender = Number(rest[0]);
    else if (key === 'Descender')
      font.descender = Number(rest[0]);
    else if (key === 'FontBBox')
      font.bbox = rest.slice(0, 4).map(Number);
    else if (key === 'IsFixedPitch')
      font.fixedPitch = rest[0] === 'true';
    else if (key === 'C') {
      const fields = Object.fromEntries(line.split(';').map((f) => f.trim().split(/\s+/)).filter((f) => f.length >= 2).map((f) => [f[0], f[1]]));
      font.glyphs.push({ code: Number(fields.C), name: fields.N, width: Number(fields.WX) });
    }
  }
  // Symbol and ZapfDingbats state no ascender or descender: their bounding box stands in.
  font.ascender ??= font.bbox[3];
  font.descender ??= font.bbox[1];
  return font;
}

/** A glyph list (name;XXXX[ XXXX]) as name and text, comments left out. */
export function parseGlyphList(source) {
  const entries = [];
  for (const line of source.split(/\r?\n/)) {
    if (line.startsWith('#') || !line.includes(';'))
      continue;
    const [name, codes] = line.split(';');
    entries.push({ name, text: codes.trim().split(/\s+/).map((c) => String.fromCodePoint(parseInt(c, 16))).join('') });
  }
  return entries;
}

/** The names of fontTools' standardGlyphOrder list, in order. */
export function parseMacintoshOrder(source) {
  const names = [...source.matchAll(/^\s*"([^"]+)",/gm)].map((m) => m[1]);
  if (names.length !== 258)
    throw new Error(`the standard Macintosh order has 258 names, read ${names.length}`);
  return names;
}

function csString(value) {
  return `"${[...value].map((c) => {
    const code = c.codePointAt(0);
    if (c === '"' || c === '\\')
      return `\\${c}`;
    if (code < 0x20 || code > 0x7E)
      return code > 0xFFFF ? `\\U${code.toString(16).toUpperCase().padStart(8, '0')}` : `\\u${code.toString(16).toUpperCase().padStart(4, '0')}`;
    return c;
  }).join('')}"`;
}

/** Splits a long literal into lines of at most `width` characters of source, joined with +. */
function wrapped(items, separator, indent, width = 110) {
  const lines = [];
  let line = '';
  for (const item of items) {
    const next = line ? `${line}${separator}${item}` : item;
    if (next.length > width && line) {
      lines.push(line + separator);
      line = item;
    } else
      line = next;
  }
  if (line)
    lines.push(line);
  return lines.map((l) => `${indent}${csString(l)}`).join(' +\n');
}

export function metricsSource(fonts) {
  const copyrights = [...new Set(fonts.flatMap((f) => f.copyright))];
  const entries = fonts.map((font) => {
    const glyphs = font.glyphs.map((g) => `${g.code} ${g.name} ${g.width}`);
    return `        new(${csString(font.name)}, ${font.ascender}, ${font.descender}, ${font.bbox.join(', ')}, ${font.fixedPitch ? 'true' : 'false'},\n${wrapped(glyphs, ' ', '            ')}),`;
  });
  return `namespace Pragmatic.Pdf.Extraction.Tables;

/// <summary>
///     The metrics of the 14 standard fonts (ISO 32000-1 §9.6.2.2): for each, the ascender, descender and bounding box in
///     thousandths of an em, and its glyphs as "code name width" triples, the code -1 where the built-in encoding has none.
///     Generated by scripts/pdf-font-tables.mjs from Adobe's Core 14 AFM files: do not edit.
/// </summary>
/// <remarks>
///     Modified from the AFM files: only the ascender, descender, bounding box, fixed pitch, and each glyph's code, name
///     and width are kept; kerning, ligatures and glyph bounding boxes are left out.
${copyrights.map((c) => `///     ${c}`).join('\n')}
///     This file and the 14 PostScript(R) AFM files it accompanies may be used, copied, and distributed for any purpose
///     and without charge, with or without modification, provided that all copyright notices are retained; that the AFM
///     files are not distributed without this file; that all modifications to this file or any of the AFM files are
///     prominently noted in the modified file(s); and that this paragraph is not modified. Adobe Systems has no
///     responsibility or obligation to support the use of the AFM files.
/// </remarks>
internal static class StandardFontTable
{
    public static readonly StandardFontMetrics[] Fonts =
    [
${entries.join('\n')}
    ];
}
`;
}

export function macintoshOrderSource(names) {
  return `namespace Pragmatic.Pdf.Extraction.Tables;

/// <summary>
///     The 258 standard Macintosh glyph names, in order: what a TrueType 'post' table of format 1 or 2 names a glyph
///     with an index below 258. Generated by scripts/pdf-font-tables.mjs from fontTools' standardGlyphOrder: do not edit.
/// </summary>
/// <remarks>Copyright (c) 2017 Just van Rossum. Redistributed under the MIT licence.</remarks>
internal static class MacintoshGlyphOrderTable
{
    public const string Names =
${wrapped(names, ' ', '        ')};
}
`;
}

export function glyphListSource(agl, dingbats) {
  const pairs = (list) => list.map((e) => `${e.name} ${[...e.text].map((c) => c.codePointAt(0).toString(16).toUpperCase()).join('_')}`);
  return `namespace Pragmatic.Pdf.Extraction.Tables;

/// <summary>
///     The Adobe Glyph List and the ZapfDingbats glyph list: glyph names and the code points they stand for, as
///     "name XXXX" pairs (several code points joined by _). Generated by scripts/pdf-font-tables.mjs from
///     adobe-type-tools/agl-aglfn: do not edit.
/// </summary>
/// <remarks>Copyright 2002-2019 Adobe (http://www.adobe.com/). Redistributed under the BSD 3-Clause licence.</remarks>
internal static class GlyphListTable
{
    /// <summary>glyphlist.txt: every glyph name of the list, for any font.</summary>
    public const string Agl =
${wrapped(pairs(agl), ' ', '        ')};

    /// <summary>zapfdingbats.txt: the names of the ZapfDingbats font, for that font alone.</summary>
    public const string ZapfDingbats =
${wrapped(pairs(dingbats), ' ', '        ')};
}
`;
}

async function main() {
  const fonts = [];
  for (const name of STANDARD_FONTS)
    fonts.push(parseAfm(await text(`${PDFBOX}${name}.afm`)));
  writeFileSync(join(OUTPUT, 'StandardFontTable.cs'), metricsSource(fonts));
  const agl = parseGlyphList(await text(`${AGL}glyphlist.txt`));
  const dingbats = parseGlyphList(await text(`${AGL}zapfdingbats.txt`));
  writeFileSync(join(OUTPUT, 'GlyphListTable.cs'), glyphListSource(agl, dingbats));
  const macintosh = parseMacintoshOrder(await text(MAC_ORDER));
  writeFileSync(join(OUTPUT, 'MacintoshGlyphOrderTable.cs'), macintoshOrderSource(macintosh));
  console.log(`${fonts.length} fonts, ${agl.length} glyph list names, ${dingbats.length} ZapfDingbats names, `
    + `${macintosh.length} Macintosh names written to ${OUTPUT}`);
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1])
  await main();
