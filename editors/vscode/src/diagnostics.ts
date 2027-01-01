// The diagnostics caldril-compile writes with `--diagnostics-out`.
//
// spec: CMP-SOURCE-009(4). The file is a JSON array with an entry for each
// diagnostic. `start` and `length` count UTF-16 code units after a byte order
// mark, which is how an editor counts them too. What is not known is left out.

export interface CompileToolPlace {
  readonly path?: string;
  readonly start?: number;
  readonly length?: number;
}

export interface CompileToolEdit {
  readonly path: string;
  readonly start: number;
  readonly length: number;
  readonly replacement: string;
}

export interface CompileToolFix {
  /** What it does, in words for people. */
  readonly description: string;
  readonly edits: readonly CompileToolEdit[];
  readonly preservesMeaning?: boolean;
  /**
   * What compiling the changed program showed. Only `caldril-compile fix` says it: a fix
   * without a state was not checked.
   */
  readonly state?: 'the-fix' | 'holds' | 'declined' | 'not-checked';
}

export interface CompileToolDiagnostic extends CompileToolPlace {
  readonly severity: 'error' | 'warning' | 'note';
  /** The `RILLnnnn` code. */
  readonly code: string;
  /** TypeScript's own code, such as `TS2322`, where the error is TypeScript's. */
  readonly externalCode?: string;
  readonly message: string;
  readonly notes?: readonly (CompileToolPlace & { readonly message: string })[];
  readonly fixes?: readonly CompileToolFix[];
}

/** The code to show: the one people look up. */
export function codeOf(diagnostic: CompileToolDiagnostic): string {
  return diagnostic.externalCode ?? diagnostic.code;
}

/** True where `caldril-compile fix` may have a repair: it repairs errors only. */
export function hasRepairs(diagnostics: readonly CompileToolDiagnostic[]): boolean {
  return diagnostics.some((entry) => entry.severity === 'error' && (entry.fixes?.length ?? 0) > 0);
}

/**
 * The one repair to offer for a diagnostic. spec: CMP-DRIVER-009(2)
 *
 * The fix, where there is one. Otherwise the first repair that holds, and
 * before the others one that keeps the program's meaning. A repair that does
 * not hold, or that nobody checked, is never offered.
 */
export function repairOf(diagnostic: CompileToolDiagnostic): CompileToolFix | undefined {
  const fixes = diagnostic.fixes ?? [];
  return (
    fixes.find((fix) => fix.state === 'the-fix') ??
    fixes.find((fix) => fix.state === 'holds' && fix.preservesMeaning) ??
    fixes.find((fix) => fix.state === 'holds')
  );
}
