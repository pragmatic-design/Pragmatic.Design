/**
 * No shipped package depends on a library the benchmarks compare against (#990).
 *
 *   node --test scripts/comparison-libraries.test.mjs
 */
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { comparisonDependencies } from './comparison-libraries.mjs';

const nuspec = (...ids) => `<?xml version="1.0" encoding="utf-8"?>
<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
  <metadata>
    <id>Pragmatic.X</id>
    <dependencies>
      <group targetFramework="net10.0">
${ids.map((id) => `        <dependency id="${id}" version="1.0.0" exclude="Build,Analyzers" />`).join('\n')}
      </group>
    </dependencies>
  </metadata>
</package>`;

test('a package with no comparison library among its dependencies has no problem', () => {
  const packages = new Map([['Pragmatic.X.1.0.0.nupkg', nuspec('Pragmatic.Result', 'Microsoft.Extensions.Logging.Abstractions')]]);
  assert.deepEqual(comparisonDependencies(packages), []);
});

test('a package that depends on a comparison library is named, with the library', () => {
  const packages = new Map([['Pragmatic.X.1.0.0.nupkg', nuspec('Pragmatic.Result', 'SixLabors.ImageSharp')]]);
  assert.deepEqual(comparisonDependencies(packages), ['Pragmatic.X.1.0.0.nupkg depends on SixLabors.ImageSharp']);
});

test('a comparison library is matched with its native-asset packages, and case does not hide it', () => {
  const packages = new Map([['Pragmatic.X.1.0.0.nupkg', nuspec('netvips.native.linux-x64', 'SkiaSharp.NativeAssets.Linux.NoDependencies')]]);
  assert.deepEqual(comparisonDependencies(packages), [
    'Pragmatic.X.1.0.0.nupkg depends on netvips.native.linux-x64',
    'Pragmatic.X.1.0.0.nupkg depends on SkiaSharp.NativeAssets.Linux.NoDependencies',
  ]);
});

test('a name that only starts like a comparison library is not one', () => {
  const packages = new Map([['Pragmatic.X.1.0.0.nupkg', nuspec('Magick.NETWorks', 'SkiaSharpener')]]);
  assert.deepEqual(comparisonDependencies(packages), []);
});

test('PdfPig is matched by the id it ships under, not by its namespace', () => {
  const packages = new Map([['Pragmatic.X.1.0.0.nupkg', nuspec('PdfPig')]]);
  assert.deepEqual(comparisonDependencies(packages), ['Pragmatic.X.1.0.0.nupkg depends on PdfPig']);
});

test('PDFium, which the page drawing is timed against, is a comparison library', () => {
  const packages = new Map([['Pragmatic.Pdf.1.0.0.nupkg', nuspec('PDFiumCore')]]);
  assert.deepEqual(comparisonDependencies(packages), ['Pragmatic.Pdf.1.0.0.nupkg depends on PDFiumCore']);
});

test('every package is judged, not only the first', () => {
  const packages = new Map([
    ['Pragmatic.A.1.0.0.nupkg', nuspec('Pragmatic.Result')],
    ['Pragmatic.B.1.0.0.nupkg', nuspec('Magick.NET-Q8-AnyCPU')],
  ]);
  assert.deepEqual(comparisonDependencies(packages), ['Pragmatic.B.1.0.0.nupkg depends on Magick.NET-Q8-AnyCPU']);
});
