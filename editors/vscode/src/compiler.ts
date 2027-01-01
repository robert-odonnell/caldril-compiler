// Running caldril-compile.

import { spawn } from 'child_process';
import * as fs from 'fs/promises';
import * as os from 'os';
import * as path from 'path';

import { CompileToolDiagnostic } from './diagnostics';

export interface CompilerRun {
  readonly exitCode: number;
  readonly stdout: string;
  readonly stderr: string;
  readonly commandLine: string;
  /** Undefined when caldril-compile stopped before it wrote them: a usage error, say. */
  readonly diagnostics?: readonly CompileToolDiagnostic[];
}

export interface RunOptions {
  readonly compiler: string;
  readonly cwd?: string;
  /** The command line, given a directory that is removed after the run. */
  readonly arguments: (scratch: string) => readonly string[];
  /** Stops the run, which is then rejected with an `AbortError`. */
  readonly signal?: AbortSignal;
}

/** Runs one caldril-compile command and reads the diagnostics it wrote as data. */
export async function runCompiler(options: RunOptions): Promise<CompilerRun> {
  const scratch = await fs.mkdtemp(path.join(os.tmpdir(), 'caldril-vscode-'));
  try {
    const diagnosticsPath = path.join(scratch, 'diagnostics.json');
    const args = [...options.arguments(scratch), '--diagnostics-out', diagnosticsPath];
    const run = await start(options, args);
    return { ...run, diagnostics: await readDiagnostics(diagnosticsPath) };
  } finally {
    await fs.rm(scratch, { recursive: true, force: true });
  }
}

async function readDiagnostics(file: string): Promise<readonly CompileToolDiagnostic[] | undefined> {
  let text: string;
  try {
    text = await fs.readFile(file, 'utf8');
  } catch {
    return undefined;
  }
  return JSON.parse(text) as CompileToolDiagnostic[];
}

function start(options: RunOptions, args: readonly string[]): Promise<CompilerRun> {
  const commandLine = [options.compiler, ...args].join(' ');
  return new Promise<CompilerRun>((resolve, reject) => {
    const child = spawn(options.compiler, args, {
      cwd: options.cwd,
      signal: options.signal,
      windowsHide: true,
    });
    let stdout = '';
    let stderr = '';
    child.stdout.setEncoding('utf8').on('data', (chunk: string) => {
      stdout += chunk;
    });
    child.stderr.setEncoding('utf8').on('data', (chunk: string) => {
      stderr += chunk;
    });
    child.on('error', reject);
    child.on('close', (code) => {
      resolve({ exitCode: code ?? -1, stdout, stderr, commandLine });
    });
  });
}
