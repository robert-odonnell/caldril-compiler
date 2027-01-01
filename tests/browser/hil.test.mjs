// spec: CMP-HIL-001(1,5,6,7)
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { loadRillCompiler } from '../../../../bin/wasm/caldril-compiler.js';

test('only a checked toolchain pack can supply HIL declarations, including on retry', async t => {
    const fetchOver = globalThis.fetch;
    let requests = 0;
    t.mock.method(globalThis, 'fetch', async (url, ...rest) => {
        const target = new URL(url);
        if (target.protocol !== 'file:') return fetchOver(url, ...rest);
        const data = await readFile(target);
        if (target.pathname.endsWith('/std/TypeScript.declarations')) {
            requests++;
            if (requests <= 3) return new Response(null, { status: 404 });
            if (requests === 4) return new Response(data.subarray(0, data.length - 1));
            if (requests === 5) data[100] ^= 1;
        }
        return new Response(data);
    });
    const compiler = await loadRillCompiler();
    const source = 'console.log("hello".slice(1));';
    function unavailable(failed, reason) {
        assert.notEqual(failed.exitCode, 0);
        assert.equal(failed.module, null);
        assert.equal(failed.diagnostics[0].code, 'RILL0111');
        assert.match(failed.error, reason);
    }

    // Plain compile uses level 4 and needs the same declarations.
    assert.equal(requests, 0);
    unavailable(await compiler.compile(source), /404/);
    assert.equal(requests, 1);
    assert.match((await compiler.run(['compile', 'Main.ts', '--level', '1'])).error, /--level requires/);
    assert.equal(requests, 1);

    await assert.rejects(compiler.prepareTypeScript(), /404/);
    assert.equal(requests, 2);
    for (const reason of [/404/, /do not match/, /do not match/]) {
        unavailable(await compiler.compile(source, { level: 4 }), reason);
    }
    assert.equal(requests, 5);

    // spec: CMP-DRIVER-008(4). A budget stop during the first parse must be retryable.
    const limited = await compiler.run(['compile', 'Main.ts', '--level', '4', '--allocation-limit', '2000000']);
    assert.notEqual(limited.exitCode, 0);
    assert.match(limited.error, /budget|limit/);
    const plain = await compiler.compile(source);
    assert.equal(plain.exitCode, 0, plain.error);
    assert.ok(plain.module.length);
    assert.equal(requests, 6);
    for (const level of [2, 3, 4]) {
        const built = await compiler.compile(source, { level, debug: true });
        assert.equal(built.exitCode, 0, built.error);
        assert.ok(built.module.length);
        assert.ok(built.debugNames);
    }

    compiler.writeText('/caldril/Test.ts', 'var value = 1;');
    const check = level => compiler.inspect(['compile', 'Test.ts', '--level', level]);
    const allowed = await check('2');
    assert.equal(allowed.exitCode, 0, allowed.error);
    assert.deepEqual(allowed.sources.map(s => s.path), ['/caldril/Test.ts']);
    const refused = await check('3');
    assert.notEqual(refused.exitCode, 0);
    assert.match(refused.error, /not in Caldril/);
    assert.ok(refused.sources[0].diagnostics.length);
    assert.equal(compiler.exists('/caldril/Test.rmod'), false);
    await compiler.prepareTypeScript();
    assert.equal(requests, 6);
});
