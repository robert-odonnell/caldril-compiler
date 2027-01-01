// Type declarations for caldril-compiler.js, the JavaScript face of the TypeScript
// compiler for the Caldril VM, compiled to .NET browser-wasm (`caldril-browser`). The command contract is
// caldril-compile's: `run` takes the argument vector a shell would pass to `caldril-compile` and
// returns its exit code and its standard output and error.

/** Where the compiler finds its runtime and its toolchain files. */
export interface LoadRillCompilerOptions {
    /** Directory holding `dotnet.js`; defaults to `./_framework/` beside the module. */
    frameworkUrl?: string | URL;
    /** Directory holding `Caldril.TypeScript.Runtime.rhil` and `TypeScript.declarations`; defaults to `./std/`. */
    toolchainUrl?: string | URL;
}

/** The result of one caldril-compile command. */
export interface RillCommandResult {
    /** caldril-compile's exit code: 0 success; see `caldril-compile help` for the others. */
    exitCode: number;
    /** Standard output (metadata, help). */
    output: string;
    /** Standard error: diagnostics with indented notes and fix descriptions. */
    error: string;
}

export interface RillCompileOptions {
    /** Names the source file, and so the module; defaults to `Main`. */
    moduleName?: string;
    /** The source's language, which is TypeScript when it is not given. */
    language?: 'typescript';
    /** Compiles for a debugger: every variable is kept, and `debugNames` holds the names. Not a release build. */
    debug?: boolean;
    /** Selects HIL as `caldril-compile compile --level` does. Omit for the default compiler. */
    level?: 2 | 3 | 4;
}

export interface RillDiagnosticLocation {
    path?: string;
    line?: number;
    column?: number;
    start?: number;
    length?: number;
}

export interface RillDiagnosticNote extends RillDiagnosticLocation {
    message: string;
}

export interface RillDiagnosticEdit {
    path: string;
    start: number;
    length: number;
    replacement: string;
}

export interface RillDiagnosticFix {
    description: string;
    edits: RillDiagnosticEdit[];
}

export interface RillDiagnostic extends RillDiagnosticNote {
    severity: string;
    refusal?: "out-of-profile" | "not-built-yet" | "limit";
    code: string;
    externalCode?: string;
    notes?: RillDiagnosticNote[];
    fixes?: RillDiagnosticFix[];
    data?: Record<string, unknown>;
}

export interface RillCompileResult extends RillCommandResult {
    diagnostics: RillDiagnostic[];
    /** The RMOD module, or null when a diagnostic stopped the compile. */
    module: Uint8Array | null;
    /** The debug-name sidecar (`.rdbg`) text of a `debug` compile; null otherwise. */
    debugNames: string | null;
}

export interface RillSourceMetadata {
    path: string;
    /** Resolved relative import closure, including this source, each path once. */
    closure: string[];
    defaultExport: boolean;
    /** Qualified compiler name; null without a default export. */
    defaultName: string | null;
    diagnostics: RillDiagnostic[];
}

export interface RillInspectionResult extends RillCommandResult {
    /** Parsed sources remain available on failure; type flags require checking. */
    sources: RillSourceMetadata[];
}

export declare class RillCompiler {
    /**
     * Does ahead of time what the first command otherwise does: verifies
     * `Caldril.TypeScript.Runtime.rhil` and prepares the profile and HIL declarations.
     *
     * Optional: a compile without it does the same work itself. It takes its turn among the commands
     * and holds the thread while it works, as a compile does. Calling it again is harmless. A failure
     * rejects the promise; the next command tries again, and reports the failure itself if it persists.
     */
    prepareTypeScript(): Promise<void>;
    /** The directory every relative path in a command resolves against (`/caldril`). */
    readonly workingDirectory: string;
    /** Runs one caldril-compile command, e.g. `['compile', '/caldril/app.rproj', '-o', '/caldril/App.rmod']`. */
    run(args: readonly string[]): Promise<RillCommandResult>;
    inspect(args: readonly string[]): Promise<RillInspectionResult>;
    /** Compiles one source text to an RMOD module. */
    compile(source: string, options?: RillCompileOptions): Promise<RillCompileResult>;
    /** The virtual file system the commands read from and write to. Paths are absolute POSIX paths. */
    writeText(path: string, contents: string): void;
    writeBytes(path: string, contents: Uint8Array | ArrayBuffer | ArrayLike<number>): void;
    readText(path: string): string | null;
    readBytes(path: string): Uint8Array | null;
    exists(path: string): boolean;
    delete(path: string): boolean;
    list(): string[];
}

/** Loads the .NET runtime and the compiler, and seeds the toolchain files. */
export declare function loadRillCompiler(options?: LoadRillCompilerOptions): Promise<RillCompiler>;
