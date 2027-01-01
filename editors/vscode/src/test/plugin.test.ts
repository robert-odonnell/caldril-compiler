// The plugin in the VSIX, loaded by a real tsserver outside this checkout.
import assert from 'node:assert/strict';
import { execFileSync, spawn } from 'node:child_process';
import { once } from 'node:events';
import * as fs from 'node:fs';
import * as os from 'node:os';
import * as path from 'node:path';
import { createInterface } from 'node:readline';
import test from 'node:test';
import { DeclarationCache } from '../declarations';
import { fileKey, readManifest } from '../project';
import { repository, requireToolchain, tools } from './built';

test('the editor library includes every runtime source and leaves the compiler declarations in place', () => {
  requireToolchain();
  const src = path.join(repository, 'components/caldril-compiler/src/csharp');
  const types = path.join(path.dirname(tools.compiler), 'typescript');
  const runtime = path.join(src, 'Caldril.TypeScript.Runtime/Library/Caldril.TypeScript.Runtime.rproj');
  const { sources } = readManifest(runtime, fs.readFileSync(runtime, 'utf8'));
  assert.ok(sources.length);
  for (const file of sources) {
    assert.deepEqual(fs.readFileSync(path.join(types, 'caldril/Caldril.TypeScript.Runtime', path.basename(file))), fs.readFileSync(file));
  }
  assert.deepEqual(fs.readFileSync(path.join(types, 'caldril/lib.profile.d.ts')),
    fs.readFileSync(path.join(src, 'Caldril.TypeScript.Frontend/Library/lib.profile.d.ts')));
  assert.ok(fs.existsSync(path.join(types, 'lib.es5.d.ts')));
});

function unpack(directory: string) {
  const archive = path.join(directory, 'caldril.vsix');
  execFileSync(process.execPath, [require.resolve('@vscode/vsce/vsce'), 'package', '--allow-missing-repository', '--out', archive],
    { cwd: path.resolve(__dirname, '../..'), windowsHide: true });
  if (process.platform === 'win32') {
    execFileSync('tar.exe', ['-xf', archive], { cwd: directory, windowsHide: true });
  } else {
    execFileSync('unzip', ['-q', archive], { cwd: directory });
  }
  const extension = path.join(directory, 'extension');
  const manifest = JSON.parse(fs.readFileSync(path.join(extension, 'package.json'), 'utf8'));
  const [plugin] = manifest.contributes.typescriptServerPlugins;
  assert.equal(plugin.enableForWorkspaceTypeScriptVersions, true);
  assert.ok(fs.statSync(path.join(extension, 'node_modules', plugin.name, 'index.js')).isFile());
  assert.ok(!fs.existsSync(path.join(extension, 'node_modules/typescript')));
  return { extension, pluginName: plugin.name as string };
}

function server(directory: string, extension: string, pluginName: string) {
  const child = spawn(process.execPath, [require.resolve('typescript/lib/tsserver.js'),
    '--disableAutomaticTypingAcquisition', '--useSingleInferredProject', '--globalPlugins', pluginName,
    '--pluginProbeLocations', extension], { cwd: directory, windowsHide: true, stdio: ['pipe', 'pipe', 'inherit'] });
  // Responses are one JSON line each, preceded by Content-Length and a blank line.
  const lines = createInterface({ input: child.stdout })[Symbol.asyncIterator]();
  let seq = 0;
  async function request(command: string, args: object) {
    const id = ++seq;
    child.stdin.write(JSON.stringify({ seq: id, type: 'request', command, arguments: args }) + '\n');
    for (;;) {
      const { value, done } = await lines.next();
      assert.ok(!done, 'tsserver exited during ' + command);
      if (!value.startsWith('{')) continue;
      const message = JSON.parse(value);
      if (message.request_seq !== id) continue;
      assert.equal(message.success, true, command + ': ' + message.message);
      return message.body;
    }
  }
  async function stop() {
    if (child.exitCode !== null || child.signalCode !== null) return;
    const exited = once(child, 'exit');
    child.kill();
    await exited;
  }
  return { request, stop };
}

test('the packaged plugin separates Caldril and ordinary files in one inferred project', { timeout: 180_000 }, async t => {
  requireToolchain();
  const dir = fs.mkdtempSync(path.join(fs.realpathSync(os.tmpdir()), 'caldril plugin '));
  let running: ReturnType<typeof server> | undefined;
  t.after(async () => {
    await running?.stop();
    fs.rmSync(dir, { recursive: true, force: true });
  });
  const { extension, pluginName } = unpack(dir);
  running = server(dir, extension, pluginName);
  const { request } = running;
  function write(name: string, text: string) {
    const file = path.join(dir, name);
    fs.mkdirSync(path.dirname(file), { recursive: true });
    fs.writeFileSync(file, text);
    return file;
  }
  const source = [
    'import { nowMs } from "caldril:clock";',
    'import { fare } from "Carriers/carriers.ts";',
    'import { opaque } from "Binary/opaque.ts";',
    'runIsolated(() => "ok");',
    'nowMs();',
    'fare();',
    'const wrong: number = "oops";',
    'const page = document.title;',
    'opaque();',
    'runIso',
  ].join('\n');
  const main = write('src/main.ts', source);
  const plain = write('src/plain.ts', source);
  const configured = write('configured/main.ts', source);
  write('configured/tsconfig.json', JSON.stringify({ files: ['main.ts', 'custom.d.ts'] }));
  write('configured/custom.d.ts', 'declare function runIsolated(cb: () => string): boolean;');
  const carrier = write('dispatch/carriers.ts', 'export function fare(): number { return 2; }');
  const library = write('dispatch/other.rproj', 'module: Carriers\nfiles:\n  carriers.ts\n');
  const binary = path.join(dir, 'Binary.rhil');
  const implementation = write('binary/opaque.ts', 'export function opaque(): string { return "ok"; }');
  const input = write('binary/Binary.rproj', 'module: Binary\nlanguage: typescript\nfiles:\n  opaque.ts\n');
  execFileSync(tools.compiler, ['compile', input, '-o', binary], { windowsHide: true });
  fs.unlinkSync(implementation);
  const cache = new DeclarationCache();
  t.after(() => cache.dispose());
  const libraries = [
    await cache.read(tools.indexer, binary),
    await cache.read(tools.indexer, path.join(path.dirname(tools.compiler), 'std', 'Caldril.TypeScript.Runtime.rhil')),
  ];
  assert.equal(await cache.read(tools.indexer, binary), libraries[0]);
  assert.doesNotMatch(fs.readFileSync(libraries[0].files[0].source, 'utf8'), /return "ok"/);
  const manifest = 'module: App\nlanguage: typescript\nfiles:\n  src\\main.ts\n  configured/main.ts\nreferences:\n  Binary.rhil\n';
  const app = write('app.rproj', manifest);
  const drive = 'c:/CaldrilExample/src/main.ts';
  await request('open', { file: drive, fileContent: source });
  const configure = (compiler = tools.compiler, checkProjects = true) => {
    const projects = [app, library].filter(file => fs.existsSync(file))
      .map(file => readManifest(file, fs.readFileSync(file, 'utf8')));
    projects.push({ directory: 'C:\\CaldrilExample', module: 'Drive', sources: ['C:\\CaldrilExample\\src\\main.ts'] });
    return request('configurePlugin', { pluginName, configuration: { checkProjects, compiler, projects, libraries } });
  };
  const errors = (file: string) => request('semanticDiagnosticsSync', { file });
  const hover = async (file: string, line: number) =>
    (await request('quickinfo', { file, line, offset: 2 })).displayString;
  const definition = async (line: number) =>
    fileKey((await request('definitionAndBoundSpan', { file: main, line, offset: 2 })).definitions[0].file);
  const completions = async (file: string) =>
    (await request('completionInfo', { file, line: 10, offset: 7 })).entries.map((entry: any) => entry.name);

  for (const file of [plain, main, configured]) await request('open', { file });
  const before = await errors(plain);
  assert.ok(before.some((error: any) => error.code === 2322));
  assert.ok(before.some((error: any) => error.code === 2307));
  const project = async (file: string) => (await request('projectInfo', { file, needFileNameList: false })).configFileName;
  assert.equal(await project(main), await project(plain));
  assert.match(await project(configured), /tsconfig.json$/);
  await configure();
  assert.deepEqual(await errors(main), []);
  assert.match(await hover(main, 4), /runIsolated.*string/);
  assert.match(await hover(main, 5), /nowMs\(\): number/);
  assert.match(await hover(main, 6), /fare\(\): number/);
  assert.match(await hover(main, 9), /opaque\(\): string/);
  assert.match(await definition(4), /\/lib\.profile\.d\.ts$/);
  assert.equal(await definition(5), fileKey(libraries[1].files.find(file => file.path === 'clock.ts')!.source));
  assert.equal(await definition(6), fileKey(carrier));
  assert.equal(await definition(9), fileKey(libraries[0].files[0].source));
  fs.writeFileSync(app, manifest.split('references:')[0]);
  await configure();
  assert.doesNotMatch(await hover(main, 9), /opaque\(\): string/);
  fs.writeFileSync(app, manifest);
  await configure();
  const caldrilNames = await completions(main);
  assert.ok(caldrilNames.includes('runIsolated') && caldrilNames.includes('provide'));
  assert.ok(!caldrilNames.includes('document'));
  const ordinaryNames = await completions(plain);
  assert.ok(ordinaryNames.includes('document'));
  assert.ok(!ordinaryNames.includes('runIsolated'));
  assert.deepEqual(await errors(plain), before);
  assert.match(await hover(configured, 4), /boolean/);
  assert.ok((await errors(configured)).some((error: any) => error.code === 2322));

  assert.deepEqual(await errors(drive), []);
  assert.match(await hover(drive, 4), /runIsolated.*string/);
  const windows = main.replaceAll('/', '\\').replace(/^[a-z]:/i, drive => drive.toUpperCase());
  assert.match(await hover(windows, 5), /nowMs\(\): number/);
  await request('change', { file: main, line: 10, offset: 1, endLine: 10, endOffset: 7,
    insertString: 'import * as clock from "caldril:clock";\nclock.' });
  const members = await request('completionInfo', { file: main, line: 11, offset: 7 });
  assert.ok(members.entries.some((entry: any) => entry.name === 'wallMs'));
  // spec: CMP-SOURCE-005(7). An import offers the five built-in modules by their caldril: names,
  // and the earlier spelling names the same file.
  await request('change', { file: main, line: 11, offset: 1, endLine: 11, endOffset: 7, insertString: 'import {} from "caldril:";' });
  const modules = (await request('completionInfo', { file: main, line: 11, offset: 22 })).entries.map((entry: any) => entry.name);
  assert.deepEqual(modules.filter((name: string) => /caldril:|TypeScript\.Runtime/.test(name)).sort(),
    ['caldril:args', 'caldril:clock', 'caldril:console', 'caldril:fs', 'caldril:utf8']);
  await request('change', { file: main, line: 11, offset: 1, endLine: 11, endOffset: 24,
    insertString: 'import { wallMs } from "Caldril.TypeScript.Runtime/clock.ts"; wallMs();' });
  assert.match((await request('quickinfo', { file: main, line: 11, offset: 56 })).displayString, /wallMs\(\): number/);
  await request('change', { file: main, line: 11, offset: 1, endLine: 11, endOffset: 64, insertString: 'const x = ;' });
  assert.deepEqual(await request('syntacticDiagnosticsSync', { file: main }), []);
  await configure(tools.compiler, false);
  assert.ok((await request('syntacticDiagnosticsSync', { file: main })).length);
  assert.ok((await errors(main)).length);
  const old = write('old/' + path.basename(tools.compiler), '');
  write('old/std/Caldril.TypeScript.Runtime.rmod', '');
  write('old/typescript/lib.es5.d.ts', '');
  await configure(old);
  assert.ok((await errors(main)).length);
  await configure(path.join(dir, 'missing', 'caldril-compile'));
  assert.ok((await errors(main)).length);
  await configure();
  assert.deepEqual(await errors(main), []);
  fs.renameSync(app, app + '.bak');
  await configure();
  assert.ok((await errors(main)).length);
  write('app.rproj', manifest.replace('main.ts', 'plain.ts'));
  await configure();
  assert.ok((await errors(main)).length);
  assert.deepEqual(await errors(plain), []);
  fs.writeFileSync(app, manifest);
  fs.writeFileSync(library, 'module: Renamed\nfiles:\n  carriers.ts\n');
  await configure();
  assert.deepEqual(await errors(main), []);
  assert.doesNotMatch(await hover(main, 6), /fare\(\): number/);
  assert.deepEqual(await errors(plain), before);

  // Navigating to a declaration should never add its internal errors to Problems.
  const clock = libraries[1].files.find(file => file.path === 'clock.ts')!.source;
  await request('open', { file: clock });
  assert.deepEqual(await errors(clock), []);
});
