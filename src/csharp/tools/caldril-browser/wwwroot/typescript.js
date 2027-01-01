// The TypeScript demo page. It fetches examples/familytree.ts, compiles it
// with the compiler in this bundle and runs the result with the runtime beside it, in a worker.
//
// Nothing here is part of either browser contract; it is a consumer of
// ./caldril-compiler.js and ./caldril-runtime.js, as ./main.js is.
//
// The program prints and exits, so there is nothing to type at: the whole interaction is pressing Run and reading what came back.

import { loadRillCompiler } from './caldril-compiler.js';

const MODULE_NAME = 'FamilyTree';
const SOURCE_URL = './examples/familytree.ts';

// The program does no waiting, so the runtime never rests between steps. This
// is only the floor the worker uses if it somehow finds itself idle.
const IDLE_SLEEP_MS = 4;

const sourceElement = document.getElementById('source');
const screenElement = document.getElementById('screen');
const runElement = document.getElementById('run');
const statusElement = document.getElementById('status');

let runtime = null;
let moduleBytes = null;

runElement.addEventListener('click', () => {
    if (moduleBytes !== null)
        run();
});

setStatus('loading the toolchain…');
try {
    const [compiler, loadedRuntime, source] = await Promise.all([
        loadRillCompiler(),
        loadRuntimeIfPresent(),
        fetchText(SOURCE_URL),
    ]);
    runtime = loadedRuntime;
    sourceElement.textContent = source;
    if (runtime === null)
        throw new Error('This bundle was built without the runtime, so there is nothing to run the program on.');

    setStatus('compiling familytree.ts…');
    const compiled = await compiler.compile(source, {
        moduleName: MODULE_NAME,
    });
    if (compiled.exitCode !== 0 || !compiled.module) {
        write(compiled.error || compiled.output || 'the compiler said nothing.');
        setStatus(`compile failed — exit code ${compiled.exitCode}`, 'bad');
    } else {
        moduleBytes = compiled.module;
        await run();
    }
} catch (failure) {
    write(failure.stack ?? failure.message);
    setStatus('the toolchain threw', 'bad');
}

// The runtime is built by a separate toolchain, so a bundle may not have it.
// A page whose whole point is running one program has nothing to offer
// without it, but it can at least say so rather than failing to load.
async function loadRuntimeIfPresent() {
    try {
        const { loadRillRuntimeInWorker } = await import('./caldril-runtime.js');
        return await loadRillRuntimeInWorker();
    } catch {
        return null;
    }
}

async function run() {
    screenElement.textContent = '';
    runElement.disabled = true;
    setStatus('running');

    let result;
    try {
        result = await runtime.run(moduleBytes, {
            allow: 'console:write',
            moduleName: MODULE_NAME,
            onOutput: write,
            idleSleepMs: IDLE_SLEEP_MS,
        });
    } catch (failure) {
        write(`\n${failure.stack ?? failure.message}\n`);
        setStatus('the runtime threw', 'bad');
        return;
    } finally {
        runElement.disabled = false;
    }

    if (result.error)
        write(`\n${result.error}`);

    // The program returns 0 when it has printed the whole tree, so the exit
    // code is worth saying: it is the difference between a page that drew some
    // text and a program that ran to the end.
    setStatus(
        result.error ? `exit code ${result.exitCode}` : `done — exit code ${result.exitCode}`,
        result.error || result.exitCode !== 0 ? 'bad' : 'good');
}

function write(text) {
    screenElement.textContent += text;
}

function setStatus(text, tone) {
    statusElement.textContent = text;
    statusElement.className = tone ?? '';
}

async function fetchText(url) {
    const response = await fetch(url);
    if (!response.ok)
        throw new Error(`${url}: ${response.status} ${response.statusText}`);
    return response.text();
}
