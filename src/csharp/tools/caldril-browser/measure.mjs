// Run from the repository root with Node 24. See measurements.md for the sampling order.
import { readFile, readdir } from 'node:fs/promises';
import { join, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import assert from 'node:assert/strict';

const [bundle = 'bin/wasm', scenario = 'examples'] = process.argv.slice(2);
assert.ok(['load', 'examples', 'typescript'].includes(scenario));
const read = path => readFile(path, 'utf8');
const fetchOver = globalThis.fetch;
globalThis.fetch = async (url, ...args) => new URL(url).protocol === 'file:'
    ? new Response(await readFile(new URL(url))) : fetchOver(url, ...args);

const started = performance.now();
const { loadRillCompiler } = await import(pathToFileURL(resolve(bundle, 'caldril-compiler.js')));
const compiler = await loadRillCompiler();
console.log('startup', Math.round(performance.now() - started));

async function measure(name, compile) {
    const samples = [];
    let first;
    for (let i = 0; i < 4; i++) {
        const start = performance.now();
        const result = await compile();
        samples.push(Math.round(performance.now() - start));
        first ??= result;
        assert.equal(result.exitCode, first.exitCode);
        assert.equal(result.error, first.error);
        if (scenario === 'typescript') assert.equal(result.exitCode, 0, result.error);
    }
    console.log(name, ...samples, first.exitCode === 0 ? 'ok' : first.error.trim());
}

if (scenario === 'examples') {
    const html = await read(join(bundle, 'index.html'));
    const hello = /<textarea id="source"[^>]*>([\s\S]*?)<\/textarea>/.exec(html)[1];
    await measure('playground', () => compiler.compile(hello));
    const source = await read(join(bundle, 'examples/familytree.ts'));
    await measure('familytree.ts', () => compiler.compile(source, { moduleName: 'FamilyTree' }));
} else if (scenario === 'typescript') {
    await measure('single', () => compiler.compile('console.log("hello".slice(1));'));
    for (const name of ['blocked-queens', 'arith-parser', 'wire-protocol', 'lisp-eval']) {
        const directory = join('components/caldril-compiler/tests/Caldril.TypeScript.Frontend.Tests/Programs', name);
        const files = await readdir(directory);
        for (const file of files.filter(file => /\.(ts|rproj)$/.test(file)))
            compiler.writeText(`/caldril/${name}/${file}`, await read(join(directory, file)));
        const manifest = files.find(file => file.endsWith('.rproj'));
        await measure(name, () => compiler.run(['compile', `/caldril/${name}/${manifest}`]));
    }
}
