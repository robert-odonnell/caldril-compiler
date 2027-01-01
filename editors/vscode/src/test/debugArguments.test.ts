import assert from 'node:assert/strict';
import test from 'node:test';

import { launchArguments } from '../debugArguments';

test('the smallest launch names the module and asks for the protocol', () => {
  assert.deepEqual(launchArguments({ modulePath: 'D:\\work\\todo.rmod' }), [
    'D:\\work\\todo.rmod',
    '--dap',
  ]);
});

test('nothing is granted unless the configuration names it', () => {
  const args = launchArguments({ modulePath: 'a.rmod', allow: [] });
  assert.ok(!args.includes('--allow'));
});

test('each grant is passed as it was written', () => {
  const args = launchArguments({
    modulePath: 'a.rmod',
    allow: ['console:read,write', 'fs:read'],
  });
  assert.deepEqual(args, [
    'a.rmod',
    '--dap',
    '--allow',
    'console:read,write',
    '--allow',
    'fs:read',
  ]);
});

test('module and source directories are passed once each', () => {
  const args = launchArguments({
    modulePath: 'a.rmod',
    modulePaths: ['D:\\bin\\std', 'D:\\bin\\std', '  ', 'D:\\other'],
    sourcePaths: ['D:\\src', 'D:\\src'],
  });
  assert.deepEqual(args, [
    'a.rmod',
    '--dap',
    '--module-path',
    'D:\\bin\\std',
    '--module-path',
    'D:\\other',
    '--source-path',
    'D:\\src',
  ]);
});

test('stopping on entry breaks on main when no entry is named', () => {
  const args = launchArguments({ modulePath: 'a.rmod', stopOnEntry: true });
  assert.deepEqual(args.slice(-2), ['--break', 'main']);
});

test('stopping on entry breaks on the entry that was named', () => {
  const args = launchArguments({
    modulePath: 'a.rmod',
    entry: 'Demo.run',
    stopOnEntry: true,
  });
  assert.ok(args.includes('--entry'));
  assert.deepEqual(args.slice(-2), ['--break', 'Demo.run']);
});

test('program arguments come last, behind the separator', () => {
  const args = launchArguments({
    modulePath: 'a.rmod',
    allow: ['args'],
    args: ['--verbose', 'input.txt'],
  });
  assert.deepEqual(args, [
    'a.rmod',
    '--dap',
    '--allow',
    'args',
    '--',
    '--verbose',
    'input.txt',
  ]);
});

test('no separator is passed when the program takes no arguments', () => {
  assert.ok(!launchArguments({ modulePath: 'a.rmod', args: [] }).includes('--'));
});

test('a budget is passed only when it is a positive whole number', () => {
  const args = launchArguments({
    modulePath: 'a.rmod',
    maxIsolates: 4,
    maxFibers: 0,
    maxQueue: -1,
  });
  assert.deepEqual(args, ['a.rmod', '--dap', '--max-isolates', '4']);
});

test('naming a pipe moves the protocol off the standard streams', () => {
  const pipePath = String.raw`\\.\pipe\caldril-dap-1`;
  const args = launchArguments({
    modulePath: 'a.rmod',
    pipePath,
    allow: ['console'],
  });
  assert.deepEqual(args, ['a.rmod', '--dap-pipe', pipePath, '--allow', 'console']);
  // The two are alternatives: a pipe carries the protocol instead of stdio,
  // never as well.
  assert.ok(!args.includes('--dap'));
});

test('an empty pipe path is no pipe at all', () => {
  assert.deepEqual(launchArguments({ modulePath: 'a.rmod', pipePath: '   ' }), [
    'a.rmod',
    '--dap',
  ]);
});
