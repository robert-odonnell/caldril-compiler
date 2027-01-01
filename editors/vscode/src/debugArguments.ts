// Turning a launch configuration into a caldril-debug command line.
//
// The debugger serves the Debug Adapter Protocol on its standard streams when
// it is given `--dap`, so the editor launches it as an adapter executable and
// everything else about the session is settled here, on the command line:
// which module, what authority, where referenced modules and moved sources
// live, and whether to stop on entry.

export interface LaunchArgumentQuery {
  /** The compiled module to debug. */
  readonly modulePath: string;
  /**
   * Serve the protocol over this pipe rather than over standard input and
   * output. Naming one is what leaves the program its own console: the
   * protocol has a channel of its own, so the standard streams stay the
   * program's and it runs in a terminal as it does under the prompt.
   */
  readonly pipePath?: string;
  /** The qualified export to run instead of the module's own main. */
  readonly entry?: string;
  /** Directories searched for referenced modules. */
  readonly modulePaths?: readonly string[];
  /** Directories searched for sources that have moved since the compile. */
  readonly sourcePaths?: readonly string[];
  /**
   * Authority values, one per `--allow`. Nothing is granted unless named, so
   * an empty list is a real answer rather than a missing one.
   */
  readonly allow?: readonly string[];
  readonly stopOnEntry?: boolean;
  readonly maxIsolates?: number;
  readonly maxFibers?: number;
  readonly maxQueue?: number;
  /** Arguments for the program itself. */
  readonly args?: readonly string[];
}

function positive(value: number | undefined): boolean {
  return typeof value === 'number' && Number.isInteger(value) && value > 0;
}

export function launchArguments(query: LaunchArgumentQuery): string[] {
  const pipePath = query.pipePath?.trim();
  const args: string[] = pipePath
    ? [query.modulePath, '--dap-pipe', pipePath]
    : [query.modulePath, '--dap'];

  if (query.entry && query.entry.trim().length > 0) {
    args.push('--entry', query.entry.trim());
  }

  // Duplicates are harmless but noisy, and the same directory often arrives
  // from both the setting and the configuration.
  const seenModulePaths = new Set<string>();
  for (const directory of query.modulePaths ?? []) {
    const value = directory.trim();
    if (value.length === 0 || seenModulePaths.has(value)) {
      continue;
    }
    seenModulePaths.add(value);
    args.push('--module-path', value);
  }

  const seenSourcePaths = new Set<string>();
  for (const directory of query.sourcePaths ?? []) {
    const value = directory.trim();
    if (value.length === 0 || seenSourcePaths.has(value)) {
      continue;
    }
    seenSourcePaths.add(value);
    args.push('--source-path', value);
  }

  for (const grant of query.allow ?? []) {
    const value = grant.trim();
    if (value.length > 0) {
      args.push('--allow', value);
    }
  }

  if (positive(query.maxIsolates)) {
    args.push('--max-isolates', String(query.maxIsolates));
  }
  if (positive(query.maxFibers)) {
    args.push('--max-fibers', String(query.maxFibers));
  }
  if (positive(query.maxQueue)) {
    args.push('--max-queue', String(query.maxQueue));
  }

  // Stopping on entry is a breakpoint on the entry function, which is what
  // the debugger already understands; the adapter places it before the
  // program starts.
  if (query.stopOnEntry) {
    const entry = query.entry?.trim();
    args.push('--break', entry && entry.length > 0 ? entry : 'main');
  }

  const programArgs = (query.args ?? []).filter((value) => value !== undefined);
  if (programArgs.length > 0) {
    args.push('--', ...programArgs);
  }

  return args;
}
