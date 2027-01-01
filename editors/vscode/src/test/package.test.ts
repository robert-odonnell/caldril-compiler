// What the extension tells the editor it adds.

import assert from 'node:assert/strict';
import * as fs from 'node:fs';
import * as path from 'node:path';
import test from 'node:test';

const root = path.resolve(__dirname, '..', '..');
const contributes = JSON.parse(fs.readFileSync(path.join(root, 'package.json'), 'utf8')).contributes;

test('the only file kind the extension defines is the TypeScript project', () => {
  assert.deepEqual(
    contributes.languages.map((language: any) => [language.id, language.extensions]),
    [['caldril-project', ['.rproj']]],
  );
  assert.deepEqual(
    contributes.grammars.map((grammar: any) => path.basename(grammar.path)),
    fs.readdirSync(path.join(root, 'syntaxes')),
  );
  assert.equal(contributes.snippets, undefined);
  assert.deepEqual(contributes.breakpoints, [{ language: 'typescript' }]);
  assert.deepEqual(contributes.debuggers[0].languages, ['typescript']);
});

test('every command offered is one the extension answers, and the other way round', () => {
  const source = fs.readFileSync(path.join(root, 'src', 'extension.ts'), 'utf8');
  const registered = [...source.matchAll(/registerCommand\('([^']+)'/g)].map((found) => found[1]);
  const offered = contributes.commands.map((command: any) => command.command);
  assert.deepEqual(registered.sort(), offered.sort());
});

test('every setting offered is read, and the other way round', () => {
  const source = fs.readFileSync(path.join(root, 'src', 'extension.ts'), 'utf8');
  const read = [...source.matchAll(/settings\(\)\.get<[^>]+>\('([^']+)'/g)].map((found) => `caldril.${found[1]}`);
  assert.deepEqual([...new Set(read)].sort(), Object.keys(contributes.configuration.properties).sort());
});
