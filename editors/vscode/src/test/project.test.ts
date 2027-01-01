import assert from 'node:assert/strict';
import * as fs from 'node:fs';
import * as os from 'node:os';
import * as path from 'node:path';
import test from 'node:test';

import { fileKey, filesOf, isLibrary, projectSources, projectsOf, readManifest } from '../project';

/** An absolute path of the system the tests run on. */
const at = (...names: string[]): string => path.resolve(path.sep, ...names);

const project = at('work', 'demo.rproj');

test('a project lists its sources in order, and only those', () => {
  const text = [
    '# the demo',
    'module: Demo',
    'main: b.ts',
    'files:',
    '  a.ts',
    '',
    '  # not this one',
    '  - src/b.ts',
    'references:',
    '  Shared.rhil',
  ];
  const sources = [at('work', 'a.ts'), at('work', 'src', 'b.ts')];
  assert.deepEqual(projectSources(project, text.join('\n')), sources);
  assert.deepEqual(projectSources(project, text.join('\r\n')), sources);
  assert.deepEqual(readManifest(project, text.join('\n')).references, [at('work', 'Shared.rhil')]);
});

test('a backslash in a project is a separator on every system', () => {
  assert.deepEqual(projectSources(project, 'files:\n  src\\b.ts'), [at('work', 'src', 'b.ts')]);
});

test('an absolute path in a project is left where it points', () => {
  assert.deepEqual(projectSources(project, `files:\n  ${at('shared', 'a.ts')}`), [at('shared', 'a.ts')]);
});

test('a file finds the projects that list it, up to the workspace folder', async () => {
  const directory = fs.mkdtempSync(path.join(os.tmpdir(), 'caldril-vscode-'));
  const inside = (...names: string[]): string => path.join(directory, ...names);
  try {
    fs.mkdirSync(inside('root', 'app', 'src'), { recursive: true });
    fs.writeFileSync(inside('outside.rproj'), 'module: O\nfiles:\n  root/app/src/a.ts\n');
    fs.writeFileSync(inside('root', 'all.rproj'), 'module: All\nfiles:\n  app/src/a.ts\n');
    fs.writeFileSync(inside('root', 'app', 'app.rproj'), 'module: App\nfiles:\n  src/a.ts\n');
    fs.writeFileSync(inside('root', 'app', 'other.rproj'), 'module: Other\nfiles:\n  src/b.ts\n');

    const source = inside('root', 'app', 'src', 'a.ts');
    const found = [inside('root', 'app', 'app.rproj'), inside('root', 'all.rproj')];
    assert.deepEqual(await projectsOf(source, inside('root')), found);
    assert.deepEqual(await projectsOf(inside('root', 'c.ts'), inside('root')), []);
    assert.deepEqual(await projectsOf(source, inside('elsewhere')), []);

    assert.deepEqual(await filesOf(found[0]), [found[0], source]);
    assert.deepEqual(await filesOf(source), [source]);
    assert.deepEqual(await filesOf(inside('missing.rproj')), [inside('missing.rproj')]);
    assert.equal(await isLibrary(source), false);
    assert.equal(await isLibrary(found[0]), true);
    fs.appendFileSync(found[0], 'main: src/a.ts\n');
    assert.equal(await isLibrary(found[0]), false);
  } finally {
    fs.rmSync(directory, { recursive: true, force: true });
  }
});

test('Windows drive case and separators agree across VS Code and tsserver', () => {
  assert.equal(fileKey('C:\\Work\\src\\main.ts'), fileKey('c:/Work/src/main.ts'));
  if (process.platform === 'linux') assert.notEqual(fileKey('/Work/main.ts'), fileKey('/work/main.ts'));
});
