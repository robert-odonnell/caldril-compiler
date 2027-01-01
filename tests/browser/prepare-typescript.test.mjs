// spec: CMP-SOURCE-005(7)
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { loadRillCompiler } from '../../../../bin/wasm/caldril-compiler.js';

test('prepareTypeScript does the first command\'s one-time work, and a failure is reported by it and by the compile', async t => {
    const requested = [];
    const fetchOver = globalThis.fetch;
    t.mock.method(globalThis, 'fetch', async (url, ...rest) => {
        const target = new URL(url);
        requested.push(target.pathname.split('/').at(-1));
        return target.protocol === 'file:' ? new Response(await readFile(target)) : fetchOver(url, ...rest);
    });
    const compiler = await loadRillCompiler();
    const compile = () => compiler.compile('await Promise.resolve(1).then(n => console.log(n));');

    // Preparing twice at once, with a compile behind it: the compile finds the work done, and the declaration pack is fetched once.
    requested.length = 0;
    const [first, second, built] = await Promise.all([compiler.prepareTypeScript(), compiler.prepareTypeScript(), compile()]);
    assert.deepEqual([first, second], [undefined, undefined]);
    assert.equal(built.exitCode, 0, built.error);
    assert.deepEqual(requested, ['TypeScript.declarations']);

    // The library does not verify: nothing prepared earlier hides it.
    const path = '/caldril/std/Caldril.TypeScript.Runtime.rhil';
    const library = compiler.readBytes(path);
    compiler.writeBytes(path, library.slice(0, library.length >> 1));
    const unread = /Cannot read the TypeScript runtime library/;
    await assert.rejects(compiler.prepareTypeScript(), unread);
    const unverified = await compile();
    assert.notEqual(unverified.exitCode, 0);
    assert.match(unverified.error, unread);

    compiler.writeBytes(path, library);
    await compiler.prepareTypeScript();
    const again = await compile();
    assert.equal(again.exitCode, 0, again.error);
    assert.deepEqual(again.module, built.module);
});
