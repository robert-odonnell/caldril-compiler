import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { loadRillCompiler, RillCompiler } from '../../src/csharp/tools/caldril-browser/wwwroot/caldril-compiler.js';

// The compiler's exports, as far as compile() uses them. No bundle is needed to refuse an option.
function stub() {
    const files = new Map();
    return {
        commands: [],
        WriteTextFile: (path, text) => files.set(path, text),
        ReadTextFile: path => files.get(path) ?? null,
        ReadBinaryFile: () => null,
        DeleteFile: path => files.delete(path),
        async RunAsync(args) { this.commands.push(args); return 0; },
        TakeStandardOutput: () => '',
        TakeStandardError: () => '',
    };
}

test('compile refuses an option it does not know, before it writes or runs anything', async () => {
    const browserTool = stub();
    const compiler = new RillCompiler(browserTool);
    await assert.rejects(compiler.compile('', { modulName: 'App' }), /^Error: unknown compile option 'modulName'; expected moduleName, language, debug, level$/);
    await assert.rejects(compiler.compile('', { toString: 1 }), /unknown compile option 'toString'/);
    assert.deepEqual(browserTool.commands, []);
    assert.equal(compiler.readText('/caldril/Main.ts'), null);
});

test('compile says what replaces an option that was removed', async () => {
    const compiler = new RillCompiler(stub());
    await assert.rejects(compiler.compile('', { packageView: { module: 'M', reference: 'M.rmod', path: 'v.json' } }), /'packageView' was removed: .*TypeScript library/);
    await assert.rejects(compiler.compile('', { language: 'typescript', standardLibrary: false }), /'standardLibrary' was removed: leave it out/);
});

test('compile takes its own options, an undefined one, and works after a refusal', async () => {
    const browserTool = stub();
    const compiler = new RillCompiler(browserTool);
    await assert.rejects(compiler.compile('', { extra: true }));
    assert.equal((await compiler.compile('', { moduleName: 'App', language: 'typescript', debug: true, packageView: undefined })).exitCode, 0);
    assert.equal(browserTool.commands[0][1], '/caldril/App.ts');
    assert.ok(browserTool.commands[0].includes('--debug'));
});

test('compile takes every option that its type declares', async () => {
    const types = await readFile(new URL('../../src/csharp/tools/caldril-browser/package/caldril-compiler.d.ts', import.meta.url), 'utf8');
    const declared = [.../interface RillCompileOptions \{([^}]*)\}/.exec(types)[1].matchAll(/^ {4}(\w+)\?:/gm)].map(match => match[1]);
    assert.ok(declared.includes('moduleName'));
    const message = await new RillCompiler(stub()).compile('', { other: 1 }).catch(error => error.message);
    assert.deepEqual(message.split('expected ')[1].split(', ').sort(), declared.sort());
});

test('loading refuses an option that was removed or that it does not know, before it fetches anything', async t => {
    const fetched = t.mock.method(globalThis, 'fetch', () => { throw new Error('fetched'); });
    await assert.rejects(loadRillCompiler({ standardLibrary: false }), /^Error: load option 'standardLibrary' was removed: leave it out/);
    await assert.rejects(loadRillCompiler({ toolchainURL: './std/' }), /^Error: unknown load option 'toolchainURL'; expected frameworkUrl, toolchainUrl$/);
    assert.equal(fetched.mock.callCount(), 0);
});

// spec: CMP-HIL-001(1,6,7)
test('compile selects one numeric level and inspect and run preserve the argument vector', async () => {
    const browserTool = stub();
    const compiler = new RillCompiler(browserTool);
    for (const level of [null, 1, 5, 2.5, '4', true, [2]])
        await assert.rejects(compiler.compile('bad', { level }), /level must be 2, 3 or 4/);
    assert.deepEqual(browserTool.commands, []);
    assert.equal(compiler.readText('/caldril/Main.ts'), null);
    for (const level of [2, 3, 4]) {
        await compiler.compile('', { level, debug: true });
        assert.deepEqual(browserTool.commands.at(-1).slice(-3), ['--level', String(level), '--debug']);
    }
    await compiler.compile('', { level: undefined });
    assert.ok(!browserTool.commands.at(-1).includes('--level'));
    const args = ['compile', 'Main.ts', '--level', '4'];
    await compiler.inspect(args);
    await compiler.run(args);
    assert.deepEqual(browserTool.commands.slice(-2), [[...args, '--metadata'], args]);
});
