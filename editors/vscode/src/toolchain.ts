// Finding the Caldril toolchain, and deciding what a compile produces.
//
// Nothing here touches the editor API, so it can be exercised on its own. The
// filesystem is reached through a narrow seam for the same reason.

import * as path from 'path';

export interface FileSystemProbe {
  /** True when the path names an existing file. */
  isFile(candidate: string): boolean;
  realpath?(candidate: string): string;
}

export interface ToolchainQuery {
  /** The configured directory, when the user named one. */
  readonly configuredPath?: string;
  /** Workspace folder paths, searched in order. */
  readonly workspaceFolders: readonly string[];
  /** True on Windows, where the tools carry a .exe suffix. */
  readonly isWindows: boolean;
  /** The directories of the system PATH. */
  readonly searchPath?: readonly string[];
  /** Windows' per-user application directory, where the installer puts Caldril by default. */
  readonly localAppData?: string;
}

export interface Toolchain {
  /** The compiler, as an absolute path or as a bare name found on PATH. */
  readonly compiler: string;
  /** The debugger, as an absolute path or as a bare name found on PATH. */
  readonly debugger: string;
  /** The declaration reader beside caldril-compile. */
  readonly indexer: string;
  /** Where the tools were found, for the output channel. */
  readonly origin: 'configured' | 'workspace' | 'path';
}

function executable(name: string, isWindows: boolean): string {
  return isWindows ? `${name}.exe` : name;
}

/**
 * Locates the tools: the configured directory first, then a `bin` directory in
 * each workspace folder, and finally the system PATH. The PATH answer is a
 * bare name, which the process launcher resolves for itself — that is the only
 * case where the tools are not known to exist before they are run.
 *
 * On Windows the installer puts `.cmd` launchers on PATH, which a process cannot
 * be started from by name. The executables are in the version its `latest`
 * junction names, so that is looked for beside each PATH directory, and then in
 * the installer's default place.
 */
export function findToolchain(
  query: ToolchainQuery,
  files: FileSystemProbe,
): Toolchain {
  const compilerName = executable('caldril-compile', query.isWindows);
  const debuggerName = executable('caldril-debug', query.isWindows);
  const indexerName = executable('caldril-index', query.isWindows);

  const directories: { directory: string; origin: Toolchain['origin'] }[] = [];
  if (query.configuredPath && query.configuredPath.trim().length > 0) {
    directories.push({ directory: query.configuredPath.trim(), origin: 'configured' });
  }
  for (const folder of query.workspaceFolders) {
    directories.push({ directory: path.join(folder, 'bin'), origin: 'workspace' });
    directories.push({ directory: folder, origin: 'workspace' });
  }

  if (query.isWindows) {
    const installed = (prefix: string) => path.join(prefix, 'share', 'caldril', 'latest');
    for (const directory of query.searchPath ?? []) {
      if (directory.trim().length > 0) {
        directories.push({ directory, origin: 'path' });
        directories.push({ directory: installed(path.dirname(directory)), origin: 'path' });
      }
    }
    if (query.localAppData) {
      directories.push({ directory: installed(path.join(query.localAppData, 'Programs', 'Caldril')), origin: 'path' });
    }
  } else {
    for (const directory of query.searchPath ?? []) {
      if (directory) directories.push({ directory, origin: 'path' });
    }
  }

  for (const { directory, origin } of directories) {
    let compiler = path.join(directory, compilerName);
    if (!query.isWindows && origin === 'path') {
      // CMP-DRIVER-008(8). The Linux installer puts symlinks on PATH.
      // The editor library and std are beside the real compiler.
      if (!files.isFile(compiler)) continue;
      compiler = files.realpath?.(compiler) ?? compiler;
    }
    const bin = path.dirname(compiler);
    const debuggerPath = path.join(bin, debuggerName);
    // Either tool alone is enough to call the directory a toolchain: the
    // compiler and the debugger are built and copied together, and reporting
    // a missing one as "no toolchain at all" would hide which is missing.
    if (!files.isFile(compiler) && !files.isFile(debuggerPath)) {
      continue;
    }
    return {
      compiler,
      debugger: debuggerPath,
      indexer: path.join(bin, indexerName),
      origin,
    };
  }

  return { compiler: compilerName, debugger: debuggerName, indexer: indexerName, origin: 'path' };
}

export type ProgramKind = 'source' | 'project' | 'module';

export function programKindOf(programPath: string): ProgramKind | undefined {
  switch (path.extname(programPath).toLowerCase()) {
    case '.ts':
      return 'source';
    case '.rproj':
      return 'project';
    case '.rmod':
      return 'module';
    default:
      return undefined;
  }
}

export interface OutputQuery {
  /** The .ts or .rproj file being compiled. */
  readonly inputPath: string;
  readonly library?: boolean;
  /** The configured output directory, empty when unset. */
  readonly outputDirectory?: string;
  /** The workspace folder a relative output directory resolves against. */
  readonly workspaceFolder?: string;
}

/**
 * Where a compile writes its module. The compiler's own default is the input
 * path with its extension replaced, which is what an unset output directory
 * reproduces; a configured directory moves the file but keeps the name, so
 * that two projects in one directory still land on two modules.
 */
export function outputPathFor(query: OutputQuery): string {
  const name = path.basename(query.inputPath, path.extname(query.inputPath)) + (query.library ? '.rhil' : '.rmod');
  const configured = query.outputDirectory?.trim();
  if (!configured) {
    return path.join(path.dirname(query.inputPath), name);
  }
  const directory = path.isAbsolute(configured)
    ? configured
    : path.resolve(query.workspaceFolder ?? path.dirname(query.inputPath), configured);
  return path.join(directory, name);
}

export interface CompileArgumentQuery {
  readonly inputPath: string;
  readonly outputPath: string;
  /** Zero, or the compiler's own default, when unset. */
  readonly errorLimit?: number;
  /** Compile for the debugger: keep every variable and write their names. */
  readonly debug?: boolean;
}

export function compileArguments(query: CompileArgumentQuery): string[] {
  // CMP-HIL-001. Debug and release use the same TypeScript level.
  const args = ['compile', '--level', '4', query.inputPath, '--output', query.outputPath];
  if (query.errorLimit !== undefined && query.errorLimit > 0) {
    args.push('--error-limit', String(query.errorLimit));
  }
  if (query.debug) {
    args.push('--debug');
  }
  return args;
}

/** The repairs of the program's errors, each checked. It writes no source. */
export function fixArguments(inputPath: string): string[] {
  return ['fix', inputPath];
}

/** The compiler's stable exit codes, as `CompileToolExitCode` numbers them. */
export const CompilerExit = {
  Success: 0,
  CompilationFailed: 1,
  UsageError: 2,
  InternalError: 4,
} as const;

export function compilerExitText(code: number): string {
  switch (code) {
    case CompilerExit.Success:
      return 'succeeded';
    case CompilerExit.CompilationFailed:
      return 'failed to compile';
    case CompilerExit.UsageError:
      return 'was invoked incorrectly';
    case CompilerExit.InternalError:
      return 'reported an internal error';
    default:
      return `exited with code ${code}`;
  }
}
