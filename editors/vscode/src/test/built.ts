// The toolchain the tests that run a real compiler or debugger use.

import assert from 'node:assert/strict';
import * as fs from 'node:fs';
import * as path from 'node:path';

import { findToolchain } from '../toolchain';

// The caldril-system checkout this repository is a component of: its `bin` holds the
// tools. Standing alone, this repository has only the compiler, and no debugger.
export const repository = path.resolve(__dirname, '..', '..', '..', '..', '..', '..');

export const tools = findToolchain(
  { workspaceFolders: [repository], isWindows: process.platform === 'win32' },
  { isFile: (candidate) => fs.statSync(candidate, { throwIfNoEntry: false })?.isFile() ?? false },
);

/** Fails, and says what to build: a skipped test looks like one that checked something. */
export function requireToolchain(): void {
  assert.notEqual(
    tools.origin,
    'path',
    `no toolchain in ${path.join(repository, 'bin')}: run \`rl run dev.build\` in caldril-system first`,
  );
}
