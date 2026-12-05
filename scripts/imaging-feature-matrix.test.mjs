import assert from 'node:assert/strict';
import { test } from 'node:test';
import { matrixPage, readCells } from './imaging-feature-matrix.mjs';

const source = (library, ...methods) => [
  'namespace X;',
  '',
  `[FeatureLibrary("${library}")]`,
  'public class Cells',
  '{',
  ...methods.flatMap(([attribute, name]) => [`    ${attribute}`, `    public void ${name}() => Run();`, '']),
  '}',
].join('\n');

test('each test is the cell its attributes name, ✗ when it shows a refusal', () => {
  const cells = readCells(new Map([
    ['a/SkiaCells.cs', source('SkiaSharp', ['[Fact, Feature("Decode", "TIFF", Refused = true)]', 'Skia_Refuses_Tiff'])],
    ['a/PragmaticCells.cs', source('Pragmatic.Imaging', ['[Fact, Feature("Decode", "TIFF")]', 'Pragmatic_Decodes_Tiff'])],
  ]));

  assert.deepEqual(cells.map((c) => [c.library, c.area, c.row, c.refused, c.test]), [
    ['Pragmatic.Imaging', 'Decode', 'TIFF', false, 'Pragmatic_Decodes_Tiff'],
    ['SkiaSharp', 'Decode', 'TIFF', true, 'Skia_Refuses_Tiff'],
  ]);
});

test('the page names the test in its cell and leaves a cell no test covers empty', () => {
  const page = matrixPage(readCells(new Map([
    ['a/P.cs', source('Pragmatic.Imaging', ['[Fact, Feature("Decode", "TIFF")]', 'P_Tiff'], ['[Fact, Feature("Decode", "GIF")]', 'P_Gif'])],
    ['a/S.cs', source('SkiaSharp', ['[Fact, Feature("Decode", "TIFF", Refused = true)]', 'S_Tiff'])],
  ])));

  assert.match(page, /\| TIFF \| ✓ `P_Tiff` \| ✗ `S_Tiff` \|  \|  \|/);
  assert.match(page, /\| GIF \| ✓ `P_Gif` \|  \|  \|  \|/);
  assert.doesNotMatch(page, /## Encode/);
});

test('a skipped test is refused: a cell is on the page only while its test runs', () => {
  assert.throws(
    () => readCells(new Map([['a/P.cs', source('Pragmatic.Imaging', ['[Fact(Skip = "later"), Feature("Decode", "TIFF")]', 'P_Tiff'])]])),
    /skipped test is no cell/,
  );
});

test('two tests for one cell, or one name twice, are refused', () => {
  assert.throws(
    () => readCells(new Map([['a/P.cs', source('Pragmatic.Imaging',
      ['[Fact, Feature("Decode", "TIFF")]', 'P_Tiff'], ['[Fact, Feature("Decode", "TIFF")]', 'P_Tiff_Again'])]])),
    /two tests, P_Tiff and P_Tiff_Again/,
  );
  assert.throws(
    () => readCells(new Map([
      ['a/P.cs', source('Pragmatic.Imaging', ['[Fact, Feature("Decode", "TIFF")]', 'Same'])],
      ['a/S.cs', source('SkiaSharp', ['[Fact, Feature("Decode", "TIFF")]', 'Same'])],
    ])),
    /Same is declared twice/,
  );
});

test('a cell outside the columns, outside the areas, or with no library is refused', () => {
  assert.throws(() => readCells(new Map([['a/P.cs', source('ImageSharp', ['[Fact, Feature("Decode", "TIFF")]', 'I_Tiff'])]])), /not a column/);
  assert.throws(() => readCells(new Map([['a/P.cs', source('SkiaSharp', ['[Fact, Feature("Paint", "TIFF")]', 'S_Tiff'])]])), /not an area/);
  assert.throws(
    () => readCells(new Map([['a/P.cs', 'public class C\n{\n    [Fact, Feature("Decode", "TIFF")]\n    public void C_Tiff() => Run();\n}\n']])),
    /no \[FeatureLibrary\]/,
  );
});

test('a [Feature] the script cannot read is refused, not left out', () => {
  assert.throws(
    () => readCells(new Map([['a/P.cs', source('SkiaSharp', ['[Fact, Feature(Areas.Decode, "TIFF")]', 'S_Tiff'])]])),
    /cannot read/,
  );
});
