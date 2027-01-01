// Focused, offline differential for the public analysis consumer. No expected
// types or diagnostic codes are copied into this test from a particular run.
import assert from "node:assert/strict";
import { execFileSync, spawnSync } from "node:child_process";
import { mkdtempSync, readFileSync, realpathSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { basename, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const args = process.argv.slice(2);
if (args.length !== 3) throw new Error("Usage: node check-analysis.mjs <TypeScript checkout> <native tsc> <caldril-index.dll>");
const [checkout, tsc, indexTool] = args.map(arg => resolve(arg));
const pin = JSON.parse(readFileSync(new URL("pinned.json", import.meta.url))).commit;
const metadata = execFileSync("go", ["version", "-m", tsc], {encoding: "utf8"});
assert.ok(metadata.includes("vcs.revision=" + pin) && metadata.includes("vcs.modified=false"), "Build tsc at the clean pinned revision");
assert.equal(execFileSync("git", ["-C", checkout, "rev-parse", "HEAD"], {encoding: "utf8"}).trim(), pin);
assert.equal(execFileSync("git", ["-C", checkout, "status", "--porcelain", "--", "tsc"], {encoding: "utf8"}),
  "", "Build the type query oracle from the clean pinned module");

// Query every exported probe constant at its declaration name. Declaration
// emit can qualify a name that TypeToString prints without a namespace.
const sources = {
  "api.cts": [
    "function convert(x: number) { return String(x); }",
    "namespace convert { export const id: number = 2; export interface Opt { radix: number } }",
    "export = convert;",
  ],
  "load.cts": [
    "import parse = require('./api.cjs');",
    "export const probeCall = parse(123);",
    "export const probeMember = parse.id;",
    "const opt: parse.Opt = { radix: 8 };",
    "export const probeOpt = opt.radix;",
    "const wrong = parse(false);",
    "const invalid = parse.missing;",
    "import absent = require('./missing');",
  ],
  "types.d.cts": ["declare class Entry { name: string } export = Entry;"],
  "ambient.d.ts": [
    "declare module 'pkg' { function calculate(x: number): boolean; export = calculate; }",
    "declare module '*.asset' with { type: 'text'; format: 'raw' } { export const content: string; }",
    "interface AbstractModuleSource { readonly tag: string }",
    "declare namespace JSX { interface Element {} interface ElementChildrenAttribute { children: {} } interface IntrinsicElements { label: { text: string } } }",
  ],
  "query.ts": [
    "import Entry from './types.cjs';",
    "import call = require('pkg');",
    "export const probeAmbient = call(5);",
    "declare const x: import('./types.cjs');",
    "export const probeInstance = x.name;",
    "declare const cls: typeof import('./types.cjs');",
    "export const probeConstructor = new cls().name;",
    "export const probeDefault = new Entry().name;",
    "import type Only = require('./types.cjs');",
    "const bad = new Only();",
  ],
  "aliases.ts": [
    "namespace Box { export function stringify(x: number) { return String(x); } export interface Shape { tag: string } }",
    "import fmt = Box.stringify;",
    "import Tag = Box.Shape;",
    "export const probeAlias = fmt(1);",
    "const item: Tag = { tag: 'v' };",
    "export const probeProperty = item.tag;",
    "import ghost = NoSuch.Child;",
    "import lost = Box.nothing;",
    "import type invalid = Box;",
  ],
  "conflict.cts": ["export const a = 1;", "const b = 2;", "export = b;"],
  "cycle.cts": ["import cyc = require('./cycle.cjs'); export = cyc;"],
  "star.ts": ["export * from './api.cjs';"],
  "lib.ts": ["export function id<T>(x: T): T { return x; }"],
  "generic.ts": [
    "import { id } from './lib';",
    "declare const local: typeof import('./lib').id<string>;",
    "export const probeGeneric = local('ok');",
    "const fn = id<number>;",
    "export const probeNumber = fn(2);",
    "local(1);",
    "fn('text');",
  ],
  "punctuation.ts": [
    "declare function id<T extends number>(n: T): T;",
    "type Empty = typeof id< /* empty */ >;",
    "const arity = id<number, string>;",
    "const trailing = id<number,>;",
    "type Wrong = typeof id<string>;",
    "id<>(1);",
    "id<number,>(2);",
    "export {};",
  ],
  "phases.ts": [
    "import source wasm from './code.wasm';",
    "export const probeSource = wasm.tag;",
    "import defer bad from './absent';",
    "import source * as invalid from './absent';",
    "import defer { id } from './lib';",
  ],
  "assets.ts": [
    "import { content } from './x.asset' with { type: 'text', format: 'raw' };",
    "export const probeText = content;",
    "import './missing.css';",
    "import * as absent from './x.asset' with { type: 'text' };",
  ],
  "records.ts": [
    "export interface RecordData { id: number }",
    "export declare const record: RecordData;",
  ],
  "read.ts": [
    "import { record } from './records';",
    "export const probeMerged = record.title;",
  ],
  "extension.ts": [
    "import './records';",
    "declare module './records' { interface RecordData { title: string } }",
  ],
  "graphics.d.cts": [
    'declare const graphics: { Point: new (x: number) => Point; "is-point"(x: unknown): boolean };',
    "export interface Point { x: number }",
    "export interface Color { name: string }",
    "export = graphics;",
  ],
  "draw.ts": [
    'import { Point, "is-point" as isPoint } from "./graphics.cjs";',
    "const pt: Point = new Point(1);",
    "export const probeCoordinate = pt.x;",
    "export const probeValid = isPoint(pt);",
    "declare const color: import('./graphics.cjs').Color;",
    "export const probeColor = color.name;",
  ],
  "static.ts": [
    "declare const flag: boolean;",
    "class Registry {",
    "  static #count: number;",
    "  static { if (flag) this.#count = 1; else this.#count = 0; }",
    "  static total = this.#count;",
    "}",
    "export const probeCount = Registry.total;",
  ],
  "resources.ts": [
    "declare function open(): AsyncDisposable & { name: string };",
    "// @ts-expect-error An async disposer alone cannot satisfy synchronous using.",
    "using wrong = open();",
    "await using resource = open();",
    "export const probeResource = resource.name;",
  ],
  "strings.ts": [
    "const text = 'abc';",
    "export const probeMatch = text.match(/a/g);",
    "export const probeIndex = probeMatch?.index;",
    "export const probeReplace = text.replace(/(a)/, (whole, capture) => capture.toUpperCase());",
    "export const probeLabel = 'date ' + new Date(0);",
  ],
  "guards.ts": [
    "interface Point { x: number }",
    "interface Line { length: string }",
    "declare const matcher: { [Symbol.hasInstance](v: Point | Line): v is Point; [Symbol.hasInstance](v: unknown): boolean };",
    "declare const item: Point | Line;",
    "export const probeGuard = item instanceof matcher ? item.x : item.length;",
  ],
  "decorators.ts": [
    "@((target, ctx) => { const kind: 'class' = ctx.kind; const value: number = new target().read(3); })",
    "class Meter {",
    "  @((_, ctx) => { const key: 'count' = ctx.name; return function (n) { return this.read(n); }; })",
    "  count = 1;",
    "  @((fn, ctx) => { const name: 'read' = ctx.name; return fn; })",
    "  read(n: number) { return n + 1; }",
    "}",
    "export const probeDecorated = new Meter().count;",
  ],
  "mixins.ts": [
    "function Named<B extends new (...args: any[]) => object>(base: B) { return class extends base { label = 'item'; }; }",
    "class Box<T> { constructor(public value: T) {} }",
    "class Row extends Named(Box)<number> {}",
    "const row = new Row(1);",
    "export const probeInherited = row.value;",
    "export const probeMixin = row.label;",
  ],
  "callbacks.tsx": [
    "declare function Grid<T>(p: { values: T[]; children: [(n: T) => T, (n: T) => T] }): JSX.Element;",
    "export const probeGrid = <Grid values={[1, 2]}>{first => first + 1}{/* gap */}{second => second + 2}</Grid>;",
  ],
  "view.tsx": [
    "const Tag = 'label' as const;",
    "export const good = <Tag text='yes' />;",
    "const bad = <Tag text={42} />;",
    "const props = { text: 'second' };",
    "const overwritten = <Tag text='first' {...props} />;",
    "declare function Child(props: { children: string }): JSX.Element;",
    "const both = <Child children='first'>second</Child>;",
  ],
};
const work = mkdtempSync(join(tmpdir(), "caldril-checked-"));
try {
  const files = Object.keys(sources);
  for (const [path, lines] of Object.entries(sources))
    writeFileSync(join(work, path), lines.join("\n") + "\n");
  const fixtureOptions = ["--module", "preserve", "--target", "es2022", "--jsx", "preserve"];
  const options = ["--ignoreConfig", "--strict", "--moduleDetection", "force", "--noImplicitOverride",
    "--allowImportingTsExtensions", ...fixtureOptions, "--lib", "es2022,esnext.disposable", "--pretty", "false",
    "--noEmit"];
  const native = spawnSync(tsc, [...options, "--listFiles", ...files], {cwd: work, encoding: "utf8", timeout: 60000});
  if (native.error) throw native.error;
  assert.ok([0, 2].includes(native.status), native.stderr + native.stdout);
  const expected = [], libraries = [];
  for (const line of native.stdout.split(/\r?\n/)) {
    if (line.startsWith("bundled:///libs/"))
      libraries.push("--lib", join(checkout, "tsc/internal/bundled/libs", basename(line)));
    if (!line.includes("error TS")) continue;
    const m = /^(.+)\((\d+),(\d+)\): error (TS\d+):/.exec(line);
    assert.ok(m && sources[m[1]], line);
    const start = sources[m[1]].slice(0, Number(m[2]) - 1).reduce((n, s) => n + s.length + 1, 0) + Number(m[3]) - 1;
    expected.push([m[1], start, m[4]]);
  }
  assert.ok(libraries.length && expected.length);
  execFileSync("dotnet", [indexTool, "index", ...files, ...libraries, ...fixtureOptions, "--error-limit", "1000",
    "--out", "out.jsonl"], {cwd: work, timeout: 90000});
  const actual = [], types = new Map();
  const [first, ...rows] = readFileSync(join(work, "out.jsonl"), "utf8").trimEnd().split("\n");
  const header = JSON.parse(first);
  assert.equal(header.kind, "header");
  assert.equal(header.truncated, false, "The index must include every diagnostic for comparison");
  for (const line of rows) {
    const item = JSON.parse(line);
    if (item.kind === "diagnostic") actual.push([item.path, item.start, item.code]);
    if (item.kind === "type" && !item.isError) types.set(item.path + ":" + item.start, item.display);
  }
  // A virtual command in the pinned module can import its internal checker.
  // Build outside the checkout and use the same options and files as tsc.
  const moduleRoot = realpathSync(join(checkout, "tsc"));
  const overlay = join(work, "overlay.json");
  const oracle = join(work, process.platform === "win32" ? "tsanalysis.exe" : "tsanalysis");
  writeFileSync(overlay, JSON.stringify({Replace: {
    [join(moduleRoot, "cmd", "tsanalysis", "main.go")]: fileURLToPath(new URL("tsanalysis/main.go", import.meta.url)),
  }}));
  execFileSync("go", ["build", "-mod=readonly", "-overlay", overlay, "-o", oracle, "./cmd/tsanalysis"],
    {cwd: moduleRoot, env: {...process.env, GOWORK: "off", GOPROXY: "off"}});

  const queries = [];
  for (const [path, lines] of Object.entries(sources)) {
    const source = lines.join("\n");
    for (const match of source.matchAll(/export const (probe\w+) =/g)) {
      // The index uses UTF-16 code units, the Go parser uses UTF-8 bytes.
      const start = match.index + "export const ".length;
      queries.push({path, name: match[1], start, offset: Buffer.byteLength(source.slice(0, start))});
    }
  }
  assert.ok(queries.length > 0);
  const displays = JSON.parse(execFileSync(oracle, [...options, ...files],
    {cwd: work, input: JSON.stringify(queries), encoding: "utf8", timeout: 60000}));
  assert.equal(displays.length, queries.length);
  for (const [i, {path, name, start}] of queries.entries()) {
    assert.equal(types.get(path + ":" + start), displays[i], path + " " + name);
  }
  assert.deepEqual(actual.sort(), expected.sort());
  console.log("Matched", queries.length, "types and", expected.length, "diagnostic codes and starts across", files.length, "files at", pin);
} finally {
  rmSync(work, {recursive: true, force: true});
}
