// The browser-side face of the TypeScript compiler for the Caldril VM.
//
// `caldril-browser` publishes caldril-compile's command contract through [JSExport]; this module
// loads the runtime, seeds the TypeScript runtime library the compiler links,
// and turns one command into { exitCode, output, error, files }.

const TOOLCHAIN_DIRECTORY = '/caldril/std';
const WORKING_DIRECTORY = '/caldril';

const RUNTIME_LIBRARY = 'Caldril.TypeScript.Runtime.rhil';

const LOAD_OPTIONS = ['frameworkUrl', 'toolchainUrl'];
const COMPILE_OPTIONS = ['moduleName', 'language', 'debug', 'level'];

// Options that were once taken, and what to do instead.
const REMOVED_OPTIONS = new Map([
    ['packageView', "write the facade as a TypeScript library, and compile a project that references it with run(['compile', 'app.rproj', ...])"],
    ['standardLibrary', 'leave it out: the runtime library is always linked, and Std is not part of this compiler'],
]);

// An option that did nothing would leave the caller with something other than what they asked for.
function checkOptions(what, options, known) {
    for (const [name, value] of Object.entries(options)) {
        if (value === undefined || known.includes(name)) continue;
        const instead = REMOVED_OPTIONS.get(name);
        throw new Error(instead === undefined
            ? `unknown ${what} option '${name}'; expected ${known.join(', ')}`
            : `${what} option '${name}' was removed: ${instead}`);
    }
}

/**
 * Loads the compiler.
 *
 * @param {object} [options]
 * @param {string} [options.frameworkUrl] Directory holding `dotnet.js`.
 *   Defaults to `./_framework/` beside this module.
 * @param {string} [options.toolchainUrl] Directory holding
 *   `Caldril.TypeScript.Runtime.rhil` and `TypeScript.declarations`. Defaults to `./std/`.
 *   Any other option is refused.
 * @returns {Promise<RillCompiler>}
 */
export async function loadRillCompiler(options = {}) {
    checkOptions('load', options, LOAD_OPTIONS);
    const frameworkUrl = new URL(options.frameworkUrl ?? './_framework/', import.meta.url);
    const toolchainUrl = new URL(options.toolchainUrl ?? './std/', import.meta.url);

    const { dotnet } = await import(new URL('dotnet.js', frameworkUrl).href);
    // The .NET Node file loader supplies arrayBuffer() but its text()
    // throws. Symbol maps are text, so give them the same file fetch
    // response the host uses for the rest of the toolchain.
    if (frameworkUrl.protocol === 'file:') {
        dotnet.withOnConfigLoaded(config => {
            for (const asset of config.resources?.wasmSymbols ?? []) {
                const url = new URL(asset.name, frameworkUrl);
                asset.pendingDownload = { name: asset.name, url: url.href, response: fetchOrThrow(url) };
            }
        });
    }
    const runtime = await dotnet.create();
    // spec: CMP-HIL-001(5). Fetch only when the driver requests its library.
    runtime.setModuleImports('caldril-toolchain', {
        fetchDeclarations: async () => (await fetchOrThrow(new URL('TypeScript.declarations', toolchainUrl))).arrayBuffer(),
        bytes: buffer => new Uint8Array(buffer),
    });
    const exports = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName);
    const browserTool = exports.Caldril.Tools.BrowserTool.BrowserTool;

    browserTool.WriteBinaryFile(
        `${TOOLCHAIN_DIRECTORY}/${RUNTIME_LIBRARY}`,
        await fetchBytes(new URL(RUNTIME_LIBRARY, toolchainUrl)));
    browserTool.Configure(WORKING_DIRECTORY, TOOLCHAIN_DIRECTORY);

    return new RillCompiler(browserTool);
}

export class RillCompiler {
    #browserTool;
    #commands = Promise.resolve();

    // A command owns its staged source, diagnostics and result, including
    // through concurrent compile() calls.
    #enqueue(action) {
        const result = this.#commands.then(action);
        this.#commands = result.then(() => {}, () => {});
        return result;
    }

    constructor(browserTool) {
        this.#browserTool = browserTool;
    }

    /**
     * Does ahead of time what the first command otherwise does: verifies the
     * runtime library and prepares the profile and HIL declarations. Optional: a compile
     * without it does the same work itself. It takes its turn among the commands,
     * and calling it again is harmless. A failure rejects the promise; the next
     * command tries again, and reports the failure itself if it persists.
     *
     * @returns {Promise<void>}
     */
    prepareTypeScript() {
        return this.#enqueue(() => this.#browserTool.WarmTypeScriptAsync());
    }

    /** The directory every relative path in a command resolves against. */
    get workingDirectory() {
        return WORKING_DIRECTORY;
    }

    /**
     * Runs one command, given the arguments a shell would pass to `caldril-compile`.
     *
     * @param {string[]} args e.g. `['compile', 'main.ts', '-o', 'Main.rmod']`
     * @returns {Promise<{exitCode: number, output: string, error: string}>}
     */
    run(args) {
        return this.#enqueue(() => this.#run(args));
    }

    async #run(args) {
        const exitCode = await this.#browserTool.RunAsync(args);
        return {
            exitCode,
            output: this.#browserTool.TakeStandardOutput(),
            error: this.#browserTool.TakeStandardError()
        };
    }

    /**
     * Compiles one source text to an RMOD module.
     *
     * @param {string} source TypeScript source text.
     * @param {object} [options]
     * @param {string} [options.moduleName] Names the source file, and so the
     *   module. Defaults to `Main`.
     * @param {'typescript'} [options.language] The source's language, which
     *   is TypeScript when it is not given.
     * @param {2|3|4} [options.level] Selects HIL as `caldril-compile compile --level` does.
     * @param {boolean} [options.debug] Compiles for a debugger, as
     *   `caldril-compile compile --debug` does: the module keeps every variable, and
     *   `debugNames` holds their names. The module is not a release build.
     *   Any other option is refused.
     * @returns {Promise<{exitCode, output, error, module: Uint8Array|null, debugNames: string|null, diagnostics: object[]}>}
     */
    compile(source, options = {}) {
        return this.#enqueue(() => this.#compile(source, options));
    }

    async #compile(source, options) {
        checkOptions('compile', options, COMPILE_OPTIONS);
        if ((options.language ?? 'typescript') !== 'typescript')
            throw new Error(`unknown language ${options.language}; expected typescript`);
        // spec: CMP-HIL-001(1). Only the three numeric levels select HIL.
        const { level } = options;
        if (level !== undefined && ![2, 3, 4].includes(level))
            throw new Error('level must be 2, 3 or 4');
        const moduleName = options.moduleName ?? 'Main';
        const sourcePath = `${WORKING_DIRECTORY}/${moduleName}.ts`;
        const modulePath = `${WORKING_DIRECTORY}/${moduleName}.rmod`;

        this.writeText(sourcePath, source);
        this.delete(modulePath);
        this.delete(`${WORKING_DIRECTORY}/${moduleName}.rdbg`);

        const diagnosticsPath = `${WORKING_DIRECTORY}/${moduleName}.diagnostics.json`;
        this.delete(diagnosticsPath);
        const args = ['compile', sourcePath, '-o', modulePath, '--diagnostics-out', diagnosticsPath];
        if (level !== undefined)
            args.push('--level', String(level));
        if (options.debug)
            args.push('--debug');

        const result = await this.#run(args);
        const diagnostics = this.readText(diagnosticsPath);
        this.delete(diagnosticsPath);
        return {
            ...result,
            diagnostics: diagnostics === null ? [] : JSON.parse(diagnostics),
            module: this.readBytes(modulePath),
            debugNames: this.readText(`${WORKING_DIRECTORY}/${moduleName}.rdbg`)
        };
    }

    /** Checks a project without emitting and reports frontend source metadata.
     * args are the compile invocation (input, references and language options).
     * Diagnostics remain available even when one source prevents checking.
     */
    async inspect(args) {
        const result = await this.run([...args, '--metadata']);
        return { ...result, sources: result.output.trim() ? JSON.parse(result.output) : [] };
    }

    writeText(path, contents) {
        this.#browserTool.WriteTextFile(path, contents);
    }

    writeBytes(path, contents) {
        this.#browserTool.WriteBinaryFile(path, contents instanceof Uint8Array ? contents : new Uint8Array(contents));
    }

    readText(path) {
        return this.#browserTool.ReadTextFile(path);
    }

    readBytes(path) {
        const bytes = this.#browserTool.ReadBinaryFile(path);
        return bytes === null ? null : new Uint8Array(bytes);
    }

    exists(path) {
        return this.#browserTool.FileExists(path);
    }

    delete(path) {
        return this.#browserTool.DeleteFile(path);
    }

    list() {
        return this.#browserTool.ListFiles();
    }
}

async function fetchBytes(url) {
    return new Uint8Array(await (await fetchOrThrow(url)).arrayBuffer());
}

async function fetchOrThrow(url) {
    const response = await fetch(url);
    if (!response.ok) {
        throw new Error(`Could not load the Caldril toolchain file '${url}': ${response.status} ${response.statusText}.`);
    }
    return response;
}
