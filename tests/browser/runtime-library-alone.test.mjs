// spec: CMP-SOURCE-005(7)
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { loadRillCompiler } from '../../../../bin/wasm/caldril-compiler.js';
import { RillRuntime } from '../../../caldril-vm/src/tools/browser/caldril-runtime.js';

// The runtime starts once in a process, so this load has a file of its own.
test('the compiler needs the TypeScript runtime library alone, and fetches it once', async t => {
    const requested = [];
    const fetchOver = globalThis.fetch;
    t.mock.method(globalThis, 'fetch', async (url, ...rest) => {
        const target = new URL(url);
        requested.push(target.pathname.split('/').at(-1));
        return target.protocol === 'file:' ? new Response(await readFile(target)) : fetchOver(url, ...rest);
    });
    const compiler = await loadRillCompiler();

    const main = "import { later } from './later.ts';\nconst pending = later(20);\nconsole.log('first', new Map([['a', 1]]).size);\nconsole.log('later', await pending);\n";
    const later = 'export async function later(n: number): Promise<number> { const m = await Promise.resolve(n); return m + 1; }\n';
    compiler.writeText('/caldril/app/main.ts', main);
    compiler.writeText('/caldril/app/later.ts', later);
    compiler.writeText('/caldril/app/app.rproj', 'module: App\nlanguage: typescript\nmain: main.ts\nfiles:\n  main.ts\n  later.ts\n');
    const built = await compiler.run(['compile', '--level', '4', '/caldril/app/app.rproj', '-o', '/caldril/app/App.rmod']);
    assert.equal(built.exitCode, 0, built.error);
    const module = compiler.readBytes('/caldril/app/App.rmod');

    compiler.writeText('/caldril/Single.ts', 'await Promise.resolve(1).then(n => console.log(n));');
    const single = await compiler.run(['compile', '--level', '4', '/caldril/Single.ts']);
    assert.equal(single.exitCode, 0, single.error);

    // The VM receives the standalone program without the compiler's objects.
    const { default: createVm } = await import('../../../../bin/wasm/caldril-vm.js');
    const vm = await createVm({ noInitialRun: true, wasmBinary: await readFile(new URL('../../../../bin/wasm/caldril-vm.wasm', import.meta.url)) });
    for (const path of ['/caldril', '/caldril/std', '/run']) vm.FS.mkdir(path);
    const run = await new RillRuntime(vm, [], []).run(module, { allow: 'console' });
    assert.equal(run.error, '');
    assert.equal(run.exitCode, 0);
    assert.equal(Buffer.from(run.output).toString(), 'first 1\nlater 21\n');

    assert.deepEqual(requested.filter(name => /\.(rhil|rmod|caldril)$/.test(name)), ['Caldril.TypeScript.Runtime.rhil']);
});
