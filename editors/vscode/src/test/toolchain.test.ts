import assert from 'node:assert/strict';
import * as path from 'node:path';
import test from 'node:test';

import {
  compileArguments,
  compilerExitText,
  findToolchain,
  fixArguments,
  outputPathFor,
  programKindOf,
} from '../toolchain';

/** An absolute path of the system the tests run on. */
const at = (...names: string[]): string => path.resolve(path.sep, ...names);

function probe(present: readonly string[]) {
  const normalized = new Set(present.map((entry) => path.normalize(entry)));
  return { isFile: (candidate: string) => normalized.has(path.normalize(candidate)) };
}

test('the configured directory wins over the workspace', () => {
  const tools = findToolchain(
    {
      configuredPath: at('caldril', 'bin'),
      workspaceFolders: [at('work')],
      isWindows: true,
    },
    probe([at('caldril', 'bin', 'caldril-compile.exe'), at('work', 'bin', 'caldril-compile.exe')]),
  );
  assert.equal(tools.origin, 'configured');
  assert.equal(tools.compiler, at('caldril', 'bin', 'caldril-compile.exe'));
  assert.equal(tools.debugger, at('caldril', 'bin', 'caldril-debug.exe'));
});

test('a workspace bin directory is found without configuration', () => {
  const tools = findToolchain(
    { workspaceFolders: [at('work')], isWindows: true },
    probe([at('work', 'bin', 'caldril-debug.exe')]),
  );
  assert.equal(tools.origin, 'workspace');
  assert.equal(tools.compiler, at('work', 'bin', 'caldril-compile.exe'));
});

test('the indexer is resolved beside the compiler', () => {
  const tools = findToolchain(
    { workspaceFolders: [at('work')], isWindows: true },
    probe([at('work', 'bin', 'caldril-compile.exe')]),
  );
  assert.equal(tools.indexer, at('work', 'bin', 'caldril-index.exe'));
});

test('a published library is a compiler object and cannot be launched', () => {
  const output = outputPathFor({ inputPath: at('work', 'lib.rproj'), library: true });
  assert.equal(output, at('work', 'lib.rhil'));
  assert.equal(programKindOf(output), undefined);
});

test('with nothing on disk the tools are left to PATH, by bare name', () => {
  const tools = findToolchain(
    { workspaceFolders: [at('work')], isWindows: true },
    probe([]),
  );
  assert.deepEqual(
    { compiler: tools.compiler, debugger: tools.debugger, origin: tools.origin },
    { compiler: 'caldril-compile.exe', debugger: 'caldril-debug.exe', origin: 'path' },
  );
});

test("on Windows the installer's launchers on PATH lead to the executables", () => {
  const latest = (...prefix: string[]) => at(...prefix, 'share', 'caldril', 'latest');
  const query = {
    workspaceFolders: [],
    isWindows: true,
    searchPath: ['', at('windows'), at('mine', 'bin')],
    localAppData: at('local'),
  };
  const standard = at('local', 'Programs', 'Caldril');
  const both = [path.join(latest('mine'), 'caldril-compile.exe'), path.join(standard, 'share', 'caldril', 'latest', 'caldril-compile.exe')];
  assert.equal(findToolchain(query, probe(both)).compiler, both[0]);
  assert.equal(findToolchain(query, probe([both[1]])).compiler, both[1]);
  assert.equal(findToolchain({ ...query, isWindows: false }, probe(both)).compiler, 'caldril-compile');
});

test('off Windows the tools carry no suffix', () => {
  const tools = findToolchain({ workspaceFolders: [], isWindows: false }, probe([]));
  assert.equal(tools.compiler, 'caldril-compile');
  assert.equal(tools.debugger, 'caldril-debug');
});

test('a program is recognized by its extension, and only those three', () => {
  assert.equal(programKindOf('a.ts'), 'source');
  assert.equal(programKindOf('a.rproj'), 'project');
  assert.equal(programKindOf('a.RMOD'), 'module');
  assert.equal(programKindOf('a.txt'), undefined);
  assert.equal(programKindOf('a'), undefined);
});

test('a module is written beside its source when nothing is configured', () => {
  assert.equal(
    outputPathFor({ inputPath: at('work', 'todo.ts') }),
    at('work', 'todo.rmod'),
  );
});

test('a relative output directory resolves against the workspace folder', () => {
  assert.equal(
    outputPathFor({
      inputPath: at('work', 'src', 'todo.ts'),
      outputDirectory: 'build',
      workspaceFolder: at('work'),
    }),
    at('work', 'build', 'todo.rmod'),
  );
});

test('an absolute output directory is taken as it stands', () => {
  assert.equal(
    outputPathFor({
      inputPath: at('work', 'todo.ts'),
      outputDirectory: at('out'),
      workspaceFolder: at('work'),
    }),
    at('out', 'todo.rmod'),
  );
});

test('a project is named after the manifest, not after its first file', () => {
  assert.equal(
    outputPathFor({ inputPath: at('work', 'demo.rproj') }),
    at('work', 'demo.rmod'),
  );
});

test('the compile command line names the level, input and output', () => {
  assert.deepEqual(compileArguments({ inputPath: 'a.ts', outputPath: 'a.rmod' }), [
    'compile',
    '--level',
    '4',
    'a.ts',
    '--output',
    'a.rmod',
  ]);
});

test('an error limit is passed only when it is a real limit', () => {
  assert.deepEqual(
    compileArguments({ inputPath: 'a.ts', outputPath: 'a.rmod', errorLimit: 5 }),
    ['compile', '--level', '4', 'a.ts', '--output', 'a.rmod', '--error-limit', '5'],
  );
  assert.deepEqual(
    compileArguments({ inputPath: 'a.ts', outputPath: 'a.rmod', errorLimit: 0 }),
    ['compile', '--level', '4', 'a.ts', '--output', 'a.rmod'],
  );
});

test('a compile for the debugger says so', () => {
  assert.deepEqual(
    compileArguments({ inputPath: 'a.ts', outputPath: 'a.rmod', debug: true }),
    ['compile', '--level', '4', 'a.ts', '--output', 'a.rmod', '--debug'],
  );
});

test('looking for repairs names the input and applies nothing', () => {
  assert.deepEqual(fixArguments('a.rproj'), ['fix', 'a.rproj']);
});

test('every exit code the compiler defines reads as something', () => {
  assert.equal(compilerExitText(0), 'succeeded');
  assert.equal(compilerExitText(1), 'failed to compile');
  assert.equal(compilerExitText(2), 'was invoked incorrectly');
  assert.equal(compilerExitText(4), 'reported an internal error');
  assert.match(compilerExitText(9), /9/);
});

test('Linux PATH links lead to the compiler and its adjacent toolchain', () => {
  const directory = at('mine', 'bin');
  const compiler = at('mine', 'share', 'caldril', 'version', 'caldril-compile');
  const tools = findToolchain({ workspaceFolders: [], isWindows: false, searchPath: [directory] }, {
    ...probe([path.join(directory, 'caldril-compile'), compiler]),
    realpath: () => compiler,
  });
  assert.equal(tools.compiler, compiler);
});
