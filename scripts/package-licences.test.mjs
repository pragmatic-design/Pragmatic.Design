/**
 * The licence and dependency table is read from the packed .nuspec files and drifts nowhere unseen (#1167).
 *
 *   node --test scripts/package-licences.test.mjs
 */
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { BEGIN, END, dependenciesOf, licenceOf, renderTable, tableSection, withTable } from './package-licences.mjs';

const nuspec = ({ licence = '<license type="file">LICENSE-MIT.txt</license>', groups = [] } = {}) => `<?xml version="1.0" encoding="utf-8"?>
<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
  <metadata>
    <id>Pragmatic.X</id>
    ${licence}
    <dependencies>
${groups.map(([target, deps]) => deps.length === 0
    ? `      <group targetFramework="${target}" />`
    : `      <group targetFramework="${target}">\n${deps.map(([id, v]) => `        <dependency id="${id}" version="${v}" exclude="Build,Analyzers" />`).join('\n')}\n      </group>`).join('\n')}
    </dependencies>
  </metadata>
</package>`;

test('the licence is named from the file the package carries, or its expression', () => {
  assert.equal(licenceOf(nuspec()), 'MIT');
  assert.equal(licenceOf(nuspec({ licence: '<license type="file">LICENSE-PolyForm-Small-Business-1.0.0.txt</license>' })),
    'PolyForm Small Business 1.0.0');
  assert.equal(licenceOf(nuspec({ licence: '<license type="expression">Apache-2.0</license>' })), 'Apache-2.0');
});

test('a licence file the table cannot name, or none, is refused rather than guessed', () => {
  assert.throws(() => licenceOf(nuspec({ licence: '<license type="file">LICENSE.txt</license>' })), /not one this table knows/);
  assert.throws(() => licenceOf(nuspec({ licence: '' })), /declares no licence/);
});

test('Pragmatic dependencies and others are told apart, across every target', () => {
  const deps = dependenciesOf(nuspec({
    groups: [
      ['net10.0', [['Pragmatic.Result', '0.0.0-gate'], ['Microsoft.EntityFrameworkCore', '10.0.10']]],
      ['net11.0', [['Pragmatic.Result', '0.0.0-gate'], ['Pragmatic.Caching', '0.0.0-gate'], ['Microsoft.EntityFrameworkCore', '11.0.1']]],
    ],
  }));
  assert.deepEqual(deps.pragmatic, ['Pragmatic.Caching', 'Pragmatic.Result']);
  assert.deepEqual([...deps.others.get('Microsoft.EntityFrameworkCore')], [['net10.0', '10.0.10'], ['net11.0', '11.0.1']]);
});

test('a row shows one version when the targets agree, and each target when they do not', () => {
  const table = renderTable(new Map([
    ['Pragmatic.B', nuspec({ groups: [['net10.0', [['OpenTelemetry', '1.15.1-beta.1']]], ['net11.0', [['OpenTelemetry', '1.15.1-beta.1']]]] })],
    ['Pragmatic.A', nuspec({ groups: [['net10.0', [['Microsoft.X', '10.0.1']]], ['net11.0', [['Microsoft.X', '11.0.0']]]] })],
  ]));
  const rows = table.split('\n').slice(2);
  assert.deepEqual(rows, [
    '| Pragmatic.A | MIT | — | Microsoft.X 10.0.1 (net10.0) / 11.0.0 (net11.0) |',
    '| Pragmatic.B | MIT | — | OpenTelemetry 1.15.1-beta.1 |',
  ]);
});

test('a package with no dependency says so in both columns', () => {
  const row = renderTable(new Map([['Pragmatic.SourceGenerator', nuspec({ groups: [['net10.0', []], ['net11.0', []]] })]])).split('\n')[2];
  assert.equal(row, '| Pragmatic.SourceGenerator | MIT | — | — |');
});

test('the section between the markers is what is compared, and replacing it leaves the rest untouched', () => {
  const doc = `# Packages\r\n\r\nBefore.\r\n\r\n${BEGIN}\r\n| old |\r\n${END}\r\n\r\nAfter.\r\n`;
  assert.equal(tableSection(doc), '| old |');
  const updated = withTable(doc, '| new |\n| row |');
  assert.equal(tableSection(updated), '| new |\n| row |');
  assert.ok(updated.startsWith('# Packages\r\n\r\nBefore.\r\n\r\n'));
  assert.ok(updated.endsWith(`${END}\r\n\r\nAfter.\r\n`));
});

test('a document without the markers is refused, not silently passed', () => {
  assert.throws(() => tableSection('# Packages\n'), /markers of the package table are missing/);
});
