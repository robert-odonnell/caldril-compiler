import assert from 'node:assert/strict';
import * as os from 'node:os';
import * as path from 'node:path';
import test from 'node:test';

import { protocolPipeExists, protocolPipeName, protocolPipePath } from '../pipe';

test('a Windows session pipe is addressed under the pipe directory', () => {
  const pipePath = protocolPipePath('session-1', true);
  // A raw template cannot end in a backslash, so the separator is appended.
  assert.ok(pipePath.startsWith(String.raw`\\.\pipe` + '\\'), pipePath);
  assert.ok(pipePath.endsWith('session-1'), pipePath);
});

test('elsewhere a session pipe is a socket file in the temporary directory', () => {
  const pipePath = protocolPipePath('session-1', false);
  assert.ok(pipePath.endsWith('.sock'), pipePath);
  assert.equal(path.dirname(pipePath), os.tmpdir());
});

test('two sessions never share a pipe', () => {
  assert.notEqual(protocolPipePath('a', true), protocolPipePath('b', true));
});

test('a pipe name is the pipe path without its directory', () => {
  assert.equal(protocolPipeName(String.raw`\\.\pipe\caldril-dap-7`), 'caldril-dap-7');
  assert.equal(protocolPipeName('/tmp/caldril-dap-7.sock'), 'caldril-dap-7.sock');
});

test('a pipe that was never created does not exist', () => {
  // The probe must answer rather than throw, whichever way it looks: a
  // debugger that failed to start leaves nothing behind to find.
  assert.equal(protocolPipeExists(protocolPipePath('absent-session')), false);
});
