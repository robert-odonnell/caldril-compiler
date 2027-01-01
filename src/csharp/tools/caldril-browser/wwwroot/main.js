// The playground page. It is a thin consumer of ./caldril-compiler.js and, when
// the bundle carries the runtime, ./caldril-runtime.js; nothing here is part of
// either browser contract.

import { loadRillCompiler } from './caldril-compiler.js';

const sourceElement = document.getElementById('source');
const stageElement = document.getElementById('stage');
const runElement = document.getElementById('run');
const statusElement = document.getElementById('status');
const outputElement = document.getElementById('output');
const downloadElement = document.getElementById('download');
const runtimeOption = document.getElementById('run-option');

let compiler = null;
let runtime = null;
let moduleUrl = null;

setStatus('loading the compiler…');
try {
    compiler = await loadRillCompiler();
    runtime = await loadRuntimeIfPresent();
    if (runtime === null) {
        runtimeOption.disabled = true;
        runtimeOption.textContent = 'compile and run (runtime not in this bundle)';
    }
    setStatus('ready');
    runElement.disabled = false;
} catch (failure) {
    setStatus(`could not load the compiler: ${failure.message}`, 'bad');
}

// The runtime is built by a separate toolchain, so a bundle may not have it.
// A page that compiles is still useful; only running is lost.
async function loadRuntimeIfPresent() {
    try {
        const { loadRillRuntime } = await import('./caldril-runtime.js');
        return await loadRillRuntime();
    } catch {
        return null;
    }
}

runElement.addEventListener('click', async () => {
    runElement.disabled = true;
    releaseModule();

    try {
        const stage = stageElement.value;

        setStatus('compiling…');
        const compiled = await compiler.compile(sourceElement.value);
        if (compiled.exitCode !== 0 || !compiled.module) {
            showText(compiled.error, compiled.output);
            setStatus(`compile failed — exit code ${compiled.exitCode}`, 'bad');
            return;
        }

        offerModule(compiled.module);
        if (stage === 'rmod') {
            showText(compiled.error, '');
            setStatus(`compiled — ${compiled.module.byteLength} bytes of RMOD`, 'good');
            return;
        }

        setStatus(`compiled ${compiled.module.byteLength} bytes — running…`);
        const result = await runtime.run(compiled.module, {
            allow: 'console:write',
        });
        showText(result.error, result.output);
        setStatus(
            result.exitCode === 0 ? 'ran — exit 0' : `ran — exit ${result.exitCode}`,
            result.exitCode === 0 ? 'good' : 'bad');
    } catch (failure) {
        outputElement.textContent = failure.stack ?? failure.message;
        setStatus('the toolchain threw', 'bad');
    } finally {
        runElement.disabled = false;
    }
});

function showText(...parts) {
    const text = parts.filter((part) => part && part.length > 0).join('\n');
    outputElement.textContent = text.length > 0 ? text : '(no output)';
}

function offerModule(bytes) {
    moduleUrl = URL.createObjectURL(new Blob([bytes], { type: 'application/octet-stream' }));
    downloadElement.href = moduleUrl;
    downloadElement.hidden = false;
}

function releaseModule() {
    if (moduleUrl !== null) {
        URL.revokeObjectURL(moduleUrl);
        moduleUrl = null;
    }
    downloadElement.hidden = true;
}

function setStatus(message, kind = '') {
    statusElement.textContent = message;
    statusElement.className = kind;
}
