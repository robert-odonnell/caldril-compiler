// The whole path, against the real toolchain.
//
// Everything else here is checked in isolation. This drives what the editor
// would drive: the compiler this repository builds, then the debugger, spoken
// to over the Debug Adapter Protocol with exactly the arguments the extension
// would pass. Without a built toolchain these tests fail and say what to build:
// a run that skipped them would look like one that checked them.

import assert from 'node:assert/strict';
import { ChildProcessWithoutNullStreams, spawn } from 'node:child_process';
import * as fs from 'node:fs';
import * as net from 'node:net';
import * as os from 'node:os';
import * as path from 'node:path';
import test from 'node:test';

import { runCompiler } from '../compiler';
import { launchArguments } from '../debugArguments';
import { protocolPipePath, waitForProtocolPipe } from '../pipe';
import { compileArguments } from '../toolchain';
import { requireToolchain, tools } from './built';

test.before(requireToolchain);

/** A Debug Adapter Protocol client, no larger than these tests need. */
class Client {
  private readonly child: ChildProcessWithoutNullStreams;
  /** Where protocol frames go: the child's stdio, or a pipe of its own. */
  private readonly protocol: { write(text: string): void };
  private buffer = Buffer.alloc(0);
  private sequence = 1;
  private readonly waiting = new Map<number, (message: any) => void>();
  private readonly events: any[] = [];
  private readonly eventWaiters: { name: string; resolve: (event: any) => void }[] = [];
  /** What the program itself wrote, when it has streams of its own. */
  private programStdout = '';

  private constructor(child: ChildProcessWithoutNullStreams, socket?: net.Socket) {
    this.child = child;
    if (socket) {
      // Over a pipe the child's streams are the program's, not the protocol's.
      this.protocol = { write: (text) => void socket.write(text) };
      socket.on('data', (chunk: Buffer) => this.receive(chunk));
      child.stdout.on('data', (chunk: Buffer) => {
        this.programStdout += chunk.toString('utf8');
      });
    } else {
      this.protocol = { write: (text) => void child.stdin.write(text) };
      child.stdout.on('data', (chunk: Buffer) => this.receive(chunk));
    }
  }

  /** The protocol on the debugger's standard streams. */
  static overStdio(command: string, args: readonly string[]): Client {
    return new Client(spawn(command, [...args], { windowsHide: true }));
  }

  /** The protocol on a pipe, leaving the program its own streams. */
  static async overPipe(
    command: string,
    args: readonly string[],
    pipePath: string,
  ): Promise<Client> {
    const child = spawn(command, [...args], { windowsHide: true });
    if (!(await waitForProtocolPipe(pipePath, 20_000))) {
      child.kill();
      throw new Error('the debugger never created its protocol pipe');
    }
    const socket = await new Promise<net.Socket>((resolve, reject) => {
      const attempt = net.connect(pipePath);
      attempt.once('connect', () => resolve(attempt));
      attempt.once('error', reject);
    });
    return new Client(child, socket);
  }

  /** Types a line into the program, as a terminal would. */
  type(line: string): void {
    this.child.stdin.write(`${line}\n`);
  }

  exited(): boolean {
    return this.child.exitCode !== null;
  }

  programOutput(): string {
    return this.programStdout;
  }

  private receive(chunk: Buffer): void {
    this.buffer = Buffer.concat([this.buffer, chunk]);
    for (;;) {
      const separator = this.buffer.indexOf('\r\n\r\n');
      if (separator < 0) {
        return;
      }
      const header = this.buffer.subarray(0, separator).toString('ascii');
      const length = /content-length:\s*(\d+)/i.exec(header);
      if (!length) {
        return;
      }
      const size = Number(length[1]);
      if (this.buffer.length < separator + 4 + size) {
        return;
      }
      const body = this.buffer.subarray(separator + 4, separator + 4 + size).toString('utf8');
      this.buffer = this.buffer.subarray(separator + 4 + size);
      const message = JSON.parse(body);
      if (message.type === 'response') {
        this.waiting.get(message.request_seq)?.(message);
        this.waiting.delete(message.request_seq);
      } else if (message.type === 'event') {
        this.events.push(message);
        const index = this.eventWaiters.findIndex((entry) => entry.name === message.event);
        if (index >= 0) {
          this.eventWaiters.splice(index, 1)[0].resolve(message);
        }
      }
    }
  }

  request(command: string, args: unknown = {}): Promise<any> {
    const seq = this.sequence++;
    const body = JSON.stringify({ seq, type: 'request', command, arguments: args });
    this.protocol.write(`Content-Length: ${Buffer.byteLength(body, 'utf8')}\r\n\r\n${body}`);
    return new Promise((resolve, reject) => {
      const timer = setTimeout(
        () => reject(new Error(`the adapter did not answer '${command}'`)),
        20_000,
      );
      this.waiting.set(seq, (message) => {
        clearTimeout(timer);
        resolve(message);
      });
    });
  }

  event(name: string): Promise<any> {
    const already = this.events.find((event) => event.event === name);
    if (already) {
      return Promise.resolve(already);
    }
    return new Promise((resolve, reject) => {
      const timer = setTimeout(
        () => reject(new Error(`the adapter never sent '${name}'`)),
        20_000,
      );
      this.eventWaiters.push({
        name,
        resolve: (event) => {
          clearTimeout(timer);
          resolve(event);
        },
      });
    });
  }

  outputText(): string {
    return this.events
      .filter((event) => event.event === 'output')
      .map((event) => event.body.output)
      .join('');
  }

  close(): void {
    this.child.kill();
  }
}

const numbersSource = [
  'function sum(values: readonly number[]): number {',
  '  let total = 0;',
  '  for (const value of values) total += value;',
  '  return total;',
  '}',
  '',
  'function report(): void {',
  '  const values = [1, 2, 3];',
  '  const total = sum(values);',
  '  console.log(total === 6 ? "numbers ok" : "numbers wrong");',
  '}',
  '',
  'report();',
  '',
].join('\n');

const echoSource = [
  'import * as Console from "Caldril.TypeScript.Runtime/console.ts";',
  '',
  'for (;;) {',
  '  const line = Console.readLine();',
  '  if (line === undefined || line === "quit") break;',
  '  console.log(line);',
  '}',
  '',
].join('\n');

/** Writes one program, compiles it, and returns the module it produced. */
async function build(
  name: string,
  text: string,
  directory: string,
  debug = false,
): Promise<{ source: string; module: string }> {
  const source = path.join(directory, `${name}.ts`);
  const module = path.join(directory, `${name}.rmod`);
  fs.writeFileSync(source, text, 'utf8');
  const compiled = await runCompiler({
    compiler: tools.compiler,
    cwd: directory,
    arguments: () => compileArguments({ inputPath: source, outputPath: module, debug }),
  });
  assert.equal(
    compiled.exitCode,
    0,
    `the compiler did not succeed: ${compiled.stderr}${compiled.stdout}`,
  );
  assert.ok(fs.existsSync(module), 'the compiler published no module');
  return { source, module };
}

test('the compiler and the debugger drive a session end to end', async () => {
  const directory = fs.mkdtempSync(path.join(os.tmpdir(), 'caldril-vscode-'));
  const { source, module } = await build('numbers', numbersSource, directory);

  const client = Client.overStdio(
    tools.debugger,
    launchArguments({
      modulePath: module,
      allow: ['console'],
    }),
  );

  try {
    const initialize = await client.request('initialize', {
      adapterID: 'caldril',
      linesStartAt1: true,
      columnsStartAt1: true,
    });
    assert.equal(initialize.success, true);
    assert.equal(initialize.body.supportsConfigurationDoneRequest, true);
    await client.event('initialized');

    assert.equal((await client.request('launch', {})).success, true);

    // Line 10 of numbers.ts carries code, so the breakpoint resolves to it
    // rather than being moved or refused.
    const breakpoints = await client.request('setBreakpoints', {
      source: { path: source },
      breakpoints: [{ line: 10 }],
    });
    assert.equal(breakpoints.success, true);
    assert.equal(
      breakpoints.body.breakpoints[0].verified,
      true,
      `the breakpoint did not verify: ${JSON.stringify(breakpoints.body.breakpoints[0])}`,
    );
    assert.equal(breakpoints.body.breakpoints[0].line, 10);

    await client.request('configurationDone', {});
    const stopped = await client.event('stopped');
    assert.equal(stopped.body.reason, 'breakpoint');

    const stack = await client.request('stackTrace', { threadId: 1 });
    assert.equal(stack.body.stackFrames[0].name, 'report');
    assert.equal(stack.body.stackFrames[0].line, 10);
    assert.equal(
      path.resolve(stack.body.stackFrames[0].source.path),
      path.resolve(source),
    );

    const scopes = await client.request('scopes', {
      frameId: stack.body.stackFrames[0].id,
    });
    assert.ok(scopes.body.scopes.some((scope: any) => scope.name === 'Locals'));

    const resumed = await client.request('continue', { threadId: 1 });
    assert.equal(resumed.success, true);

    await client.event('terminated');
    // The program's own output arrives as protocol output rather than on the
    // protocol stream, which is the whole reason a breakpointed run is
    // readable at all.
    assert.match(client.outputText(), /numbers ok/);

    await client.request('disconnect', {});
  } finally {
    client.close();
    fs.rmSync(directory, { recursive: true, force: true });
  }
});

test('a TypeScript program shows its variables by name, and a watch evaluates one', async () => {
  const directory = fs.mkdtempSync(path.join(os.tmpdir(), 'caldril-vscode-'));
  const source = path.join(directory, 'names.ts');
  const module = path.join(directory, 'names.rmod');
  fs.writeFileSync(
    source,
    [
      'class Person {',
      '  constructor(public name: string, public age: number) {}',
      '}',
      'function counter(start: number): () => number {',
      '  let count = start;',
      '  return () => {',
      '    count++;',
      '    return count;',
      '  };',
      '}',
      'function show(names: string[]): void {',
      '  shown.push(names.at(0) ?? "");',
      '  const who = new Person("ada", 36);',
      '  const next = counter(who.age);',
      '  console.log(names.at(0) ?? "", next());',
      '  const later = 1;',
      '  console.log(later);',
      '}',
      'const shown: string[] = [];',
      'show(["first", "second"]);',
      '',
    ].join('\n'),
    'utf8',
  );
  const compile = async (debug: boolean) => {
    const compiled = await runCompiler({
      compiler: tools.compiler,
      cwd: directory,
      arguments: () => compileArguments({ inputPath: source, outputPath: module, debug }),
    });
    assert.equal(compiled.exitCode, 0, compiled.stderr);
  };
  const open = async (lines: number[]) => {
    const client = Client.overStdio(
      tools.debugger,
      launchArguments({
        modulePath: module,
        allow: ['console'],
      }),
    );
    await client.request('initialize', { adapterID: 'caldril', linesStartAt1: true });
    await client.event('initialized');
    await client.request('launch', {});
    await client.request('setBreakpoints', {
      source: { path: source },
      breakpoints: lines.map((line) => ({ line })),
    });
    await client.request('configurationDone', {});
    await client.event('stopped');
    return client;
  };
  const localsOf = async (client: Client, frame: number) => {
    const stack = await client.request('stackTrace', { threadId: 1 });
    const frameId = stack.body.stackFrames[frame].id;
    const scopes = await client.request('scopes', { frameId });
    const locals = scopes.body.scopes.find((scope: any) => scope.name === 'Locals');
    const shown = await client.request('variables', { variablesReference: locals.variablesReference });
    const named = new Map<string, any>(shown.body.variables.map((variable: any) => [variable.name, variable]));
    return { frameId, named, scopes: scopes.body.scopes };
  };

  let client: Client | undefined;
  try {
    await compile(true);
    client = await open([8]);

    // In the closure: the variable it captured, after its change.
    const inner = await localsOf(client, 0);
    assert.equal(inner.named.get('count')?.value, '37');
    const count = await client.request('evaluate', { expression: 'count', frameId: inner.frameId });
    assert.equal(count.body.result, '37');

    // Its caller: a parameter, and locals up to the call, but not the one after it.
    const outer = await localsOf(client, 1);
    assert.ok(outer.named.has('names') && outer.named.has('who') && outer.named.has('next'));
    assert.ok(!outer.named.has('later'));
    const evaluate = (expression: string) =>
      client!.request('evaluate', { expression, frameId: outer.frameId });
    assert.equal((await evaluate('who.name')).body.result, '"ada"');
    assert.equal((await evaluate('names[1]')).body.result, '"second"');
    assert.equal((await evaluate('later')).success, false);

    // Each value has its TypeScript type, and opens into its members.
    assert.equal(outer.named.get('names')?.type, 'string[]');
    const who = outer.named.get('who');
    assert.deepEqual([who?.type, who?.value], ['Person', 'Person { name: "ada", age: 36 }']);
    const members = await client.request('variables', { variablesReference: who.variablesReference });
    assert.deepEqual(
      members.body.variables.map((variable: any) => [variable.name, variable.type, variable.value]),
      [['name', 'string', '"ada"'], ['age', 'number', '36']],
    );

    // The file's own variables have a scope of their own.
    assert.deepEqual(outer.scopes.map((scope: any) => scope.name), ['Locals', 'Module', 'Registers']);
    const own = await client.request('variables', { variablesReference: outer.scopes[1].variablesReference });
    assert.deepEqual(own.body.variables.map((variable: any) => [variable.name, variable.value]), [['shown', '["first"]']]);
    assert.equal((await evaluate('shown[0]')).body.result, '"first"');
    client.close();

    // The module compiled again without names: the file beside it is of the other build.
    await compile(false);
    client = await open([15]);
    assert.match(client.outputText(), /names\.rdbg is not used/);
    const plain = await localsOf(client, 0);
    assert.ok(!plain.named.has('who'));
    assert.deepEqual(plain.scopes.map((scope: any) => scope.name), ['Locals', 'Registers']);
  } finally {
    client?.close();
    fs.rmSync(directory, { recursive: true, force: true });
  }
});

test('stopping on entry stops at the first line of main', async () => {
  const directory = fs.mkdtempSync(path.join(os.tmpdir(), 'caldril-vscode-'));
  // The extension debugs what it compiled with names. A release build has none for a file's own statements.
  const { module } = await build('numbers', numbersSource, directory, true);

  const client = Client.overStdio(
    tools.debugger,
    launchArguments({
      modulePath: module,
      allow: ['console'],
      stopOnEntry: true,
    }),
  );

  try {
    await client.request('initialize', { adapterID: 'caldril' });
    await client.event('initialized');
    await client.request('launch', {});
    await client.request('configurationDone', {});
    await client.event('stopped');

    const stack = await client.request('stackTrace', { threadId: 1 });
    const frame = stack.body.stackFrames[0];
    assert.equal(frame.name, 'main');
    // A program's entry is its own statements, and the first of numbers.ts is line 13.
    assert.equal(frame.line, 13);
    assert.equal(frame.instructionPointerReference, '0x00000000');

    await client.request('disconnect', {});
  } finally {
    client.close();
    fs.rmSync(directory, { recursive: true, force: true });
  }
});

const settle = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));

test('over a pipe the program keeps its own console', async () => {
  // echo.ts reads a line and writes it back, which is exactly what cannot
  // work while the protocol owns standard input.
  const directory = fs.mkdtempSync(path.join(os.tmpdir(), 'caldril-vscode-'));
  const { module } = await build('echo', echoSource, directory);
  const pipePath = protocolPipePath(`console-${Date.now()}`);

  const client = await Client.overPipe(
    tools.debugger,
    launchArguments({
      modulePath: module,
      pipePath,
      allow: ['console'],
    }),
    pipePath,
  );

  try {
    await client.request('initialize', { adapterID: 'caldril' });
    await client.event('initialized');
    await client.request('launch', {});
    await client.request('configurationDone', {});

    // The program is now waiting on its own standard input, which the
    // protocol never touched. Type into it the way a terminal would.
    client.type('hello');
    await settle(1500);

    assert.match(
      client.programOutput(),
      /hello/,
      `the program never echoed what was typed: ${JSON.stringify(client.programOutput())}`,
    );
    // It echoed onto its own stream, not into the protocol.
    assert.doesNotMatch(client.outputText(), /hello/);

    client.type('quit');
    await client.event('terminated');
  } finally {
    client.close();
    fs.rmSync(directory, { recursive: true, force: true });
  }
});

// spec: VM-DIAG-012(14)
test('in a terminal the debugger stays until Enter, so the output can be read', {
  skip: process.platform === 'linux' ? false : 'util-linux script supplies the terminal',
}, async () => {
  const directory = fs.mkdtempSync(path.join(os.tmpdir(), 'caldril-vscode-'));
  const { module } = await build('numbers', numbersSource, directory);
  const pipePath = protocolPipePath(`terminal-${Date.now()}`);
  const command = [
    tools.debugger,
    ...launchArguments({
      modulePath: module,
      pipePath,
      allow: ['console'],
    }),
  ].map((part) => `'${part.replaceAll("'", "'\\''")}'`).join(' ');

  const client = await Client.overPipe('script', ['-qfec', command, '/dev/null'], pipePath);
  try {
    await client.request('initialize', { adapterID: 'caldril' });
    await client.event('initialized');
    await client.request('launch', {});
    await client.request('configurationDone', {});
    await client.event('terminated');
    await client.request('disconnect');
    await settle(1000);

    assert.match(client.programOutput(), /numbers ok[^]*Press Enter to close this terminal/);
    assert.equal(client.exited(), false, 'the terminal closed with the output');
    client.type('');
    await settle(1000);
    assert.equal(client.exited(), true, 'Enter did not close the terminal');
  } finally {
    client.close();
    fs.rmSync(directory, { recursive: true, force: true });
  }
});

test('on the standard streams a console read reports end of input', async () => {
  // The protocol owns standard input here, so the program has to be told
  // there is no console rather than be allowed to read protocol frames.
  const directory = fs.mkdtempSync(path.join(os.tmpdir(), 'caldril-vscode-'));
  const { module } = await build('echo', echoSource, directory);

  const client = Client.overStdio(
    tools.debugger,
    launchArguments({
      modulePath: module,
      allow: ['console'],
    }),
  );

  try {
    await client.request('initialize', { adapterID: 'caldril' });
    await client.event('initialized');
    await client.request('launch', {});
    await client.request('configurationDone', {});

    // End of input ends echo.ts's loop, so the program finishes instead of
    // hanging or eating a frame.
    const exited = await client.event('exited');
    assert.equal(exited.body.exitCode, 0);

    // Nothing of the protocol reached the program's output: a frame header is
    // what it used to echo back.
    assert.doesNotMatch(client.outputText(), /Content-Length/);

    // And the protocol still works, which it would not if a frame had gone
    // missing on the way in.
    assert.equal((await client.request('threads', {})).success, true);
  } finally {
    client.close();
    fs.rmSync(directory, { recursive: true, force: true });
  }
});
