// Where the protocol channel lives, and when it is ready to be connected to.
//
// Serving the protocol over a pipe is what leaves the debugged program its own
// standard streams, and so its console. The editor is the client, so the
// debugger must have created the pipe before the editor connects — and the
// probe for that has to be one that does not itself connect, or it would take
// the single connection the debugger is waiting for.

import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';

/** The pipe a session uses, addressed the way this platform addresses one. */
export function protocolPipePath(id: string, isWindows = process.platform === 'win32'): string {
  const name = `caldril-dap-${process.pid}-${id}`;
  return isWindows ? `\\\\.\\pipe\\${name}` : path.join(os.tmpdir(), `${name}.sock`);
}

/** The pipe's own name, which is how Windows lists it. */
export function protocolPipeName(pipePath: string): string {
  const prefix = '\\\\.\\pipe\\';
  return pipePath.startsWith(prefix) ? pipePath.slice(prefix.length) : path.basename(pipePath);
}

/**
 * True once the pipe exists.
 *
 * A Windows named pipe does not answer `fs.existsSync`, and opening it by path
 * to find out would consume the debugger's one connection; listing the pipe
 * directory answers without connecting to anything. Elsewhere the socket is an
 * ordinary file.
 */
export function protocolPipeExists(
  pipePath: string,
  isWindows = process.platform === 'win32',
): boolean {
  try {
    if (!isWindows) {
      return fs.existsSync(pipePath);
    }
    return fs.readdirSync('\\\\.\\pipe\\').includes(protocolPipeName(pipePath));
  } catch {
    return false;
  }
}

/** Waits for the pipe, giving up after `timeoutMs`. */
export async function waitForProtocolPipe(
  pipePath: string,
  timeoutMs = 15_000,
  intervalMs = 50,
): Promise<boolean> {
  const deadline = Date.now() + timeoutMs;
  for (;;) {
    if (protocolPipeExists(pipePath)) {
      return true;
    }
    if (Date.now() >= deadline) {
      return false;
    }
    await new Promise((resolve) => setTimeout(resolve, intervalMs));
  }
}
