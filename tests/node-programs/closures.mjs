// Outer variables assigned inside a function, and read after it ran: where TypeScript still narrows the variable to the
// value it had before the call, a compiler that believes it reads the old value.
import { Programs } from "./node.mjs";

// name: the declaration of x, the expression that assigns it from v (a number, 1 to 3), and the reads that suit it.
const optional = ["nullish", "ternary", "ifSet", "ifUnset", "notSet", "template", "emit", "assign", "argument", "typeof", "bang", "returned", "equalsNew", "laterCallback", "loop", "object", "array"];
export const variables = {
  undefTyped: ["let x: number | undefined = undefined;", "v", optional, "undefined"],
  undefNoInit: ["let x: number | undefined;", "v", optional, "undefined"],
  nullTyped: ["let x: number | null = null;", "v", optional, "null"],
  strUndef: ["let x: string | undefined = undefined;", "`s${v}`", optional, "undefined"],
  strNull: ["let x: string | null = null;", "`s${v}`", optional, "null"],
  boolUndef: ["let x: boolean | undefined = undefined;", "v > 1", optional, "undefined"],
  objUndef: ["let x: { n: number } | undefined = undefined;", "{ n: v }", ["objNullish", "objTernary", "objIf", "ifUnset", "notSet", "objChain", "objBang"], "undefined"],
  objNull: ["let x: { n: number } | null = null;", "{ n: v }", ["objNullish", "objTernary", "objIf", "ifUnset", "notSet", "objChain", "objBang"], "null"],
  arrUndef: ["let x: number[] | undefined = undefined;", "[v]", ["nullish", "ternary", "ifSet", "ifUnset", "notSet", "emit", "assign"], "undefined"],
  setToUndef: ["let x: number | undefined = 7;", "(v > 9 ? v : undefined)", optional, "undefined"],
  setToNull: ["let x: string | null = \"a\";", "(v > 9 ? \"b\" : null)", optional, "null"],
  asUndef: ["let x = undefined as number | undefined;", "v", optional, "undefined"],
  asNull: ["let x = null as number | null;", "v", optional, "null"],
  boolean: ["let x = false;", "true", ["plain", "ifBool", "ifNot", "and", "template", "emit", "equalsBool", "argument", "assign", "returned", "loop", "object", "ternaryBool", "laterCallback"], "false"],
  booleanTrue: ["let x = true;", "false", ["plain", "ifBool", "ifNot", "and", "template", "emit", "equalsBool", "argument", "assign", "returned", "loop", "object", "ternaryBool"], "false"],
  booleanTyped: ["let x: boolean = false;", "true", ["plain", "ifBool", "ifNot", "and", "template", "emit", "equalsBool", "argument", "assign", "returned", "loop", "object", "ternaryBool"], "false"],
  counter: ["let x = 0;", "x + v", ["plain", "template", "emit", "arith", "greater", "equalsNumber", "argument", "assign", "returned", "loop", "object"], "0"],
  counterTyped: ["let x: number = 0;", "x + v", ["plain", "template", "emit", "arith", "greater", "equalsNumber", "argument", "assign"], "0"],
  string: ["let x = \"\";", "x + `s${v}`", ["plain", "template", "emit", "length", "argument", "assign", "returned", "object"], "\"\""],
  union: ["let x: \"a\" | \"b\" = \"a\";", "\"b\"", ["plain", "template", "emit", "switch", "argument", "assign", "returned", "equalsLit", "length", "object"], "\"a\""],
  numOrStr: ["let x: number | string = 0;", "`s${v}`", ["plain", "template", "emit", "typeofStr", "argument", "assign", "arithIfNumber"], "0"],
  strOrNum: ["let x: number | string = \"\";", "v", ["plain", "template", "emit", "typeofStr", "argument", "assign", "arithIfNumber"], "0"],
  literalUnion: ["let x: 0 | 1 = 0;", "1", ["plain", "template", "emit", "argument", "assign", "arith", "greater"], "0"],
  objUnion: ["let x: { k: \"a\"; n: number } | { k: \"b\"; s: string } = { k: \"a\", n: 0 };", "{ k: \"b\", s: `s${v}` }", ["kind"], ""],
  array: ["let x: number[] = [];", "[...x, v]", ["plain", "emit", "length", "assign"], "[]"],
  record: ["let x: Record<string, number> = {};", "{ ...x, [`k${v}`]: v }", ["emit"], "{}"],
};
const typeOf = d => /^let x: (.*?)(?: = .*)?;$/.exec(d)?.[1] ?? (/ as (.*);$/.exec(d)?.[1] ?? { "false": "boolean", "true": "boolean", "0": "number", "\"\"": "string" }[/= (.*);/.exec(d)[1]]);

// How x is read. {T} is its type.
const one = e => `result.emit(${e});`;
export const reads = {
  nullish: () => one("x ?? \"none\""), ternary: a => one(`x === ${a} ? "none" : x`), ifSet: a => `if (x !== ${a}) result.emit(x); else result.emit("none");`,
  ifUnset: a => `if (x === ${a}) result.emit("none"); else result.emit("set");`, notSet: a => one(`x !== ${a}`), template: () => one("`${x}`"), emit: () => one("[x ?? null]"),
  assign: () => "const y: {T} = x;\nresult.emit([y ?? null]);", argument: () => "function show(y: {T}): string { return `${y ?? \"none\"}`; }\nresult.emit(show(x));", typeof: () => one("typeof x"), bang: () => one("[x!]"),
  returned: () => "const back = (): {T} => x;\nresult.emit([back() ?? null]);", equalsNew: () => one("x === ({V})"), laterCallback: () => "result.emit([0].map(z => x ?? \"none\"));", loop: () => "for (const z of [0, 1]) result.emit(x ?? \"none\");", object: () => one("{ x: x ?? null }"), array: () => "const ys: ({T})[] = [x];\nresult.emit(ys.map(y => y ?? \"none\"));",
  objNullish: () => one("(x ?? { n: -1 }).n"), objTernary: a => one(`x === ${a} ? -1 : x.n`), objIf: a => `if (x !== ${a}) result.emit(x.n); else result.emit("none");`, objChain: () => one("x?.n ?? -1"), objBang: () => one("x!.n"),
  plain: () => "const y = x;\nresult.emit(y);", ifBool: () => "if (x) result.emit(\"yes\"); else result.emit(\"no\");", ifNot: () => "if (!x) result.emit(\"no\");\nresult.emit(\"end\");", and: () => one("x && ns.length > 0"), equalsBool: () => one("x === true"), ternaryBool: () => one("x ? 1 : 2"),
  arith: () => one("x + 1"), greater: () => one("x > 0"), equalsNumber: () => one("x === 0"), length: () => one("x.length"), switch: () => "switch (x) { case \"a\": result.emit(1); break; default: result.emit(2); }", equalsLit: () => one("x === \"a\""),
  typeofStr: () => one("typeof x === \"string\""), arithIfNumber: () => "if (typeof x === \"number\") result.emit(x + 1); else result.emit(\"text\");", kind: () => "if (x.k === \"a\") result.emit(x.n); else result.emit(\"b\");",
};

// What runs the assignment, SET, with v (a sort calls its comparator as often as it likes, and on two elements once); the forms from `forOf` on assign outside a function.
export const runs = {
  forEach: "vs.forEach(v => { SET });", forEachIndex: "vs.forEach((v, i) => { SET });", map: "const m = vs.map(v => { SET return v; });", filter: "const m = vs.filter(v => { SET return true; });",
  reduce: "const m = vs.reduce((a, v) => { SET return a + v; }, 0);", sort: "const m = [...vs].sort((a, b) => { const v = 1; SET return a - b; });", some: "const m = vs.some(v => { SET return false; });", find: "const m = vs.find(v => { SET return false; });",
  flatMap: "const m = vs.flatMap(v => { SET return [v]; });", mapForEach: "new Map<string, number>(vs.map(v => [`k${v}`, v])).forEach(v => { SET });", setForEach: "new Set<number>(vs).forEach(v => { SET });",
  own: "function each(f: (v: number) => void): void { for (const v of vs) f(v); }\neach(v => { SET });", arrow: "const set = (v: number): void => { SET };\nfor (const v of vs) set(v);", arrowDirect: "const set = (v: number): void => { SET };\nif (vs.length > 0) set(vs[0]);",
  declaration: "function set(v: number): void { SET }\nfor (const v of vs) set(v);", iife: "((v: number): void => { if (vs.length > 0) { SET } })(1);", method: "const o = { set(v: number): void { SET } };\nfor (const v of vs) o.set(v);", nested: "vs.forEach(w => { [w].forEach(v => { SET }); });",
  replace: "const m = vs.join(\"\").replace(/\\d/g, d => { const v = Number(d); SET return d; });", from: "const m = Array.from({ length: vs.length }, (z, v) => { SET return v; });", tryCatch: "try { vs.forEach(v => { SET }); } catch (e) { }", inIf: "if (ns.length > 0) { vs.forEach(v => { SET }); }", inLoop: "for (const z of ns) { vs.forEach(v => { SET }); }",
  forOf: "for (const v of vs) { SET }", forIndex: "for (let i = 0; i < vs.length; i++) { const v = vs[i]; SET }", direct: "if (vs.length > 0) { const v = vs[0]; SET }", forEachThenDirect: "vs.forEach(v => { SET });\nif (vs.length > 5) { const v = 1; SET }",
};
export const outside = ["forOf", "forIndex", "direct"];

function program(vn, run, read, ran, inFunction) {
  const [decl, value, , absent] = variables[vn];
  const T = typeOf(decl);
  const body = [decl, runs[run].replaceAll("SET", `x = ${value};`), reads[read](absent).replaceAll("{T}", T).replaceAll("{V}", value.includes("x +") ? "1" : value.replaceAll("v", "1"))].join("\n");
  return `const ns: number[] = [1, 2];\nconst vs: number[] = ns.filter(n => n > ${ran ? 0 : 9});\n` + (inFunction ? `function main(): void {\n${body}\n}\nmain();\n` : body + "\n");
}

/** Every variable with every read, with every way of running the assignment, and every read with every such way; in a function and out of one. */
export function closures() {
  const set = new Programs();
  const add = (v, run, read, ran, f) => { if (read !== "bang" && read !== "objBang" || ran) set.add(`${v}|${run}|${read}|${ran ? 1 : 0}|${f ? "function" : "module"}`, program(v, run, read, ran, f)); };
  for (const v of Object.keys(variables)) for (const read of variables[v][2]) for (const ran of [true, false]) for (const f of [false, true]) add(v, "forEach", read, ran, f);
  for (const v of Object.keys(variables)) for (const run of Object.keys(runs)) variables[v][2].slice(0, 4).forEach((read, i) => add(v, run, read, true, i % 2 === 1));
  for (const run of Object.keys(runs)) for (const v of ["undefTyped", "boolean", "counter"]) for (const read of variables[v][2]) add(v, run, read, true, false);
  return set.list;
}

// Forms outside that grid: other things TypeScript narrows, and what is changed in place.
const H = "const ns: number[] = [1, 2];\n";
const forms = {
  conditionUndef: "let x: number | undefined = ns.length > 9 ? 1 : undefined;\nif (x === undefined) { ns.forEach(v => { x = v; }); result.emit(x ?? -1); }",
  conditionNull: "let x: string | null = ns.length > 9 ? \"a\" : null;\nconst set = (): void => { x = \"b\"; };\nif (x === null) { set(); result.emit(x ?? \"none\"); }",
  conditionBool: "let x = ns.length > 9;\nif (!x) { ns.forEach(v => { x = true; }); if (x) result.emit(\"yes\"); else result.emit(\"no\"); }",
  conditionNumber: "let n = ns.length - 2;\nif (n === 0) { ns.forEach(v => { n += v; }); result.emit(n); result.emit(n + 1); result.emit(`${n}`); }",
  conditionString: "let s = ns.length > 9 ? \"b\" : \"a\";\nif (s === \"a\") { ns.forEach(v => { s = \"b\"; }); result.emit(s); result.emit(s.length); result.emit(`${s}!`); }",
  guardReturn: "function f(): number {\n  let x: number | undefined = undefined;\n  ns.forEach(v => { x = v; });\n  if (x === undefined) return -1;\n  return x;\n}\nresult.emit(f());",
  whileLoop: "let more = true;\nlet n = 0;\nconst step = (): void => { n++; if (n > 3) more = false; };\nwhile (more) step();\nresult.emit(n);",
  doneLoop: "let done = false;\nlet n = 0;\nconst step = (): void => { n++; if (n > 3) done = true; };\nwhile (!done) { step(); if (n > 50) break; }\nresult.emit(n);",
  forLoopFlag: "let stop = false;\nlet n = 0;\nconst step = (v: number): void => { n += v; if (n >= 3) stop = true; };\nfor (let i = 1; i < 10 && !stop; i++) step(i);\nresult.emit(n);",
  field: "class C { last: number | undefined = undefined;\n  add(v: number): void { this.last = v; }\n  run(): number { this.last = undefined; for (const v of ns) this.add(v); return this.last ?? -1; } }\nresult.emit(new C().run());",
  fieldForEach: "class C { last: number | undefined = undefined;\n  run(): number { this.last = undefined; ns.forEach(v => { this.last = v; }); return this.last ?? -1; } }\nresult.emit(new C().run());",
  fieldFlag: "class C { ok = false;\n  mark(): void { this.ok = true; }\n  run(): string { this.ok = false; this.mark(); return this.ok ? \"yes\" : \"no\"; } }\nresult.emit(new C().run());",
  fieldGuard: "class C { cur: string | null = null;\n  next(): void { this.cur = \"a\"; }\n  run(): string { if (this.cur === null) { this.next(); return this.cur ?? \"none\"; } return \"had\"; } }\nresult.emit(new C().run());",
  fieldFlagGuard: "class C { ok = false;\n  mark(): void { this.ok = true; }\n  run(): string { if (!this.ok) { this.mark(); if (this.ok) return \"yes\"; return \"no\"; } return \"had\"; } }\nresult.emit(new C().run());",
  fieldNumberGuard: "class C { n = 0;\n  add(): void { this.n++; }\n  run(): number { if (this.n === 0) { this.add(); return this.n; } return -1; } }\nresult.emit(new C().run());",
  fieldUnread: "class C { last: number | undefined = undefined;\n  run(): number { ns.forEach(v => { this.last = v; }); return this.last ?? -1; } }\nresult.emit(new C().run());",
  property: "const s: { last: number | undefined } = { last: undefined };\nns.forEach(v => { s.last = v; });\nresult.emit(s.last ?? -1);",
  propertyReset: "const s: { last: number | undefined } = { last: 5 };\ns.last = undefined;\nns.forEach(v => { s.last = v; });\nresult.emit(s.last ?? -1);",
  propertyFlagReset: "const s: { ok: boolean } = { ok: true };\ns.ok = false;\nns.forEach(v => { s.ok = true; });\nresult.emit(s.ok ? \"yes\" : \"no\");",
  propertyGuard: "const s: { last: number | null } = { last: null };\nconst set = (o: { last: number | null }): void => { o.last = 4; };\nif (s.last === null) { set(s); result.emit(s.last ?? -1); }",
  propertyFlagEmit: "const s: { ok: boolean } = { ok: true };\ns.ok = false;\nns.forEach(v => { s.ok = true; });\nresult.emit(s.ok);",
  propertyFlagNoReset: "const s: { ok: boolean } = { ok: false };\nns.forEach(v => { s.ok = true; });\nresult.emit(s.ok);",
  propertyFlagReturn: "class C { ok = false;\n  mark(): void { this.ok = true; }\n  run(): boolean { this.ok = false; this.mark(); return this.ok; } }\nresult.emit(new C().run());",
  lengthGuardNoCallback: "const out: number[] = [];\nif (out.length === 0) { out.push(1); result.emit(out.length); }",
  lengthGuardTest: "const out: number[] = [];\nif (out.length === 0) { out.push(1); if (out.length > 0) result.emit(\"some\"); else result.emit(\"none\"); }",
  lengthGuardAfter: "const out: number[] = [];\nif (out.length === 0) { out.push(1); }\nresult.emit(out.length);",
  sizeGuardNoCallback: "const m = new Set<number>();\nif (m.size === 0) { m.add(1); result.emit(m.size); }",
  flagAndIf: "let x = false;\nns.forEach(v => { x = true; });\nif (x && ns.length > 0) result.emit(\"yes\"); else result.emit(\"no\");",
  flagIfAnd: "let x = false;\nns.forEach(v => { x = true; });\nif (ns.length > 0 && x) result.emit(\"yes\"); else result.emit(\"no\");",
  flagOrIf: "let x = false;\nns.forEach(v => { x = true; });\nif (x || ns.length > 9) result.emit(\"yes\"); else result.emit(\"no\");",
  flagNotAndIf: "let x = false;\nns.forEach(v => { x = true; });\nif (!x && ns.length > 0) result.emit(\"no\"); else result.emit(\"yes\");",
  flagNotValue: "let x = false;\nns.forEach(v => { x = true; });\nconst y = !x;\nresult.emit(y);",
  flagOrValue: "let x = false;\nns.forEach(v => { x = true; });\nconst y = x || ns.length > 9;\nresult.emit(y);",
  flagEmitObject: "let found = false;\nns.forEach(v => { if (v === 2) found = true; });\nresult.emit({ found });",
  flagEmitObjectNotFound: "let found = false;\nns.forEach(v => { if (v === 9) found = true; });\nresult.emit({ found });",
  flagTernaryInIf: "let x = false;\nns.forEach(v => { x = true; });\nif (x) result.emit({ x }); else result.emit(\"no\");",
  undefUnsetReturn: "let x: number | undefined = undefined;\nns.forEach(v => { x = v; });\nif (x === undefined) result.emit(\"none\");\nresult.emit(\"end\");",
  undefSetThenRead: "let x: number | undefined = undefined;\nns.forEach(v => { x = v; });\nif (x !== undefined) { const y: number = x; result.emit(y); } else result.emit(\"none\");",
  undefTypeofThenRead: "let x: number | undefined = undefined;\nns.forEach(v => { x = v; });\nif (typeof x === \"number\") result.emit(x); else result.emit(\"none\");",
  undefBangArith: "let x: number | undefined = undefined;\nns.forEach(v => { x = v; });\nresult.emit(x! + 1);",
  nodeBestLoose: "let best: { n: number } | undefined;\nns.forEach(v => { if (best === undefined || v > best.n) best = { n: v }; });\nresult.emit(best === undefined ? -1 : best.n);",
  inferredFirst: "let best: number | undefined = ns.at(0);\nns.forEach(v => { best = v; });\nresult.emit(best ?? -1);",
  inferredFirstCleared: "let best: number | undefined = ns[0];\nns.forEach(v => { best = undefined; });\nresult.emit(best ?? -1);",
  alias: "type Mode = \"a\" | \"b\";\nlet mode: Mode = \"a\";\nns.forEach(v => { mode = \"b\"; });\nresult.emit(mode);",
  aliasOptional: "type Last = number | undefined;\nlet x: Last = undefined;\nns.forEach(v => { x = v; });\nresult.emit(x ?? -1);",
  directBetween: "let x: number | undefined = undefined;\nns.forEach(v => { x = v; });\nif (ns.length > 9) x = 7;\nresult.emit(x ?? -1);",
  directBefore: "let x: number | undefined = undefined;\nif (ns.length > 9) x = 7;\nns.forEach(v => { x = v; });\nresult.emit(x ?? -1);",
  loopAround: "let x: number | undefined = undefined;\nfor (const n of ns) { result.emit(x ?? -1); [n].forEach(v => { x = v; }); }",
  loopAroundDirect: "let x: number | undefined = undefined;\nfor (const n of ns) { result.emit(x ?? -1); [n].forEach(v => { x = v; }); if (n > 9) x = 5; }",
  propertyNumberReset: "const s = { n: 3 };\ns.n = 0;\nns.forEach(v => { s.n += v; });\nresult.emit(s.n);",
  aliasProperty: "const s: { last: number | undefined } = { last: 5 };\nconst t = s;\ns.last = undefined;\nt.last = 4;\nresult.emit(s.last ?? -1);",
  element: "const xs: (number | undefined)[] = [5];\nxs[0] = undefined;\nns.forEach(v => { xs[0] = v; });\nresult.emit(xs[0] ?? -1);",
  recordKey: "const r: Record<string, number | null> = {};\nr[\"a\"] = null;\nns.forEach(v => { r[\"a\"] = v; });\nresult.emit(r[\"a\"] ?? -1);",
  arrayPush: "const out: number[] = [];\nns.forEach(v => { out.push(v); });\nresult.emit(out);\nresult.emit(out.length);",
  arrayLengthGuard: "const out: number[] = [];\nif (out.length === 0) { ns.forEach(v => { out.push(v); }); result.emit(out.length); result.emit(`${out.length}`); result.emit(out.length + 1); }",
  arrayElement: "const out: number[] = [0, 0];\nns.forEach((v, i) => { out[i] = v; });\nresult.emit(out[1]);",
  recordCount: "const r: Record<string, number> = {};\nns.forEach(v => { r[`k${v}`] = (r[`k${v}`] ?? 0) + 1; });\nresult.emit(r);",
  mapCount: "const m = new Map<string, number>();\nns.forEach(v => { m.set(`k${v}`, (m.get(`k${v}`) ?? 0) + v); });\nresult.emit([...m.entries()].map(([k, n]) => `${k}=${n}`));\nresult.emit(m.size);",
  mapSizeGuard: "const m = new Map<string, number>();\nif (m.size === 0) { ns.forEach(v => { m.set(`k${v}`, v); }); result.emit(m.size); }",
  setAdd: "const s = new Set<number>();\nns.forEach(v => { s.add(v); });\nresult.emit(s.size);",
  objectCount: "const o = { n: 0, s: \"\" };\nns.forEach(v => { o.n += v; o.s += `${v}`; });\nresult.emit(o.n);\nresult.emit(o.s);",
  plusEquals: "let n = 0;\nns.forEach(v => { n += v; });\nresult.emit(n);\nresult.emit(n === 0);\nresult.emit(n > 0 ? \"some\" : \"none\");",
  increment: "let n = 0;\nns.forEach(() => { n++; });\nresult.emit(n);\nif (n === 0) result.emit(\"none\"); else result.emit(\"some\");",
  minMax: "let best: number | undefined = undefined;\nns.forEach(v => { if (best === undefined || v > best) best = v; });\nresult.emit(best ?? -1);",
  nullishAssign: "let x: number | undefined = undefined;\nns.forEach(v => { x ??= v; });\nresult.emit(x ?? -1);",
  readInside: "let last: number | undefined = undefined;\nconst seen: number[] = [];\nns.forEach(v => { seen.push(last ?? -1); last = v; });\nresult.emit(seen);",
  readInsideAndAfter: "let last: number | undefined = undefined;\nconst seen: number[] = [];\nns.forEach(v => { seen.push(last ?? -1); last = v; });\nresult.emit(seen);\nresult.emit(last ?? -1);",
  secondCallback: "let last: number | undefined = undefined;\nns.forEach(v => { last = v; });\nconst get = (): number => last ?? -1;\nresult.emit(get());",
  closedSwitch: "let mode: \"a\" | \"b\" | \"c\" = \"a\";\nns.forEach(v => { mode = v === 2 ? \"c\" : \"b\"; });\nresult.emit({ mode });\nconst modes: string[] = [mode];\nresult.emit(modes);",
  reassignedAfter: "let x: number | undefined = undefined;\nns.forEach(v => { x = v; });\nx = x ?? 9;\nresult.emit(x);",
  resetBetween: "let x: number | undefined = undefined;\nfor (const n of ns) { x = undefined; [n].forEach(v => { x = v; }); result.emit(x ?? -1); }",
  finallyRead: "let x: number | undefined = undefined;\ntry { ns.forEach(v => { x = v; }); } finally { result.emit(x ?? -1); }",
  destructured: "let x: number | undefined = undefined;\nns.forEach(v => { [x] = [v]; });\nresult.emit(x ?? -1);",
  spreadAfter: "let x: { a?: number } | undefined = undefined;\nns.forEach(v => { x = { a: v }; });\nconst o: { a?: number; b: number } = { b: 1, ...(x ?? {}) };\nresult.emit(o.a ?? -1);",
  parameter: "function f(x: number | undefined): number { x = undefined; ns.forEach(v => { x = v; }); return x ?? -1; }\nresult.emit(f(5));",
  parameterGuard: "function f(x: number | undefined): number { if (x === undefined) { ns.forEach(v => { x = v; }); return x ?? -1; } return x; }\nresult.emit(f(undefined));",
  generator: "let x: number | undefined = undefined;\nfunction* g(): Generator<number> { for (const v of ns) { x = v; yield v; } }\nfor (const v of g()) { }\nresult.emit(x ?? -1);",
  getter: "let x: number | undefined = undefined;\nclass C { get v(): number { x = 4; return 1; } }\nconst n = new C().v;\nresult.emit(x ?? -1);",
  constructorSets: "let x: number | undefined = undefined;\nclass C { constructor() { x = 4; } }\nconst c = new C();\nresult.emit(x ?? -1);",
};
// The ways to write such a read so that it is checked, over the same types.
const rewrites = {
  forOfUndef: "let x: number | undefined = undefined;\nfor (const v of ns) x = v;\nresult.emit(x ?? -1);\nresult.emit(x === undefined);",
  forOfNull: "let x: { n: number } | null = null;\nfor (const v of ns) x = { n: v };\nresult.emit(x === null ? -1 : x.n);",
  forOfFlag: "let x = false;\nfor (const v of ns) if (v === 2) x = true;\nresult.emit(x ? \"yes\" : \"no\");",
  forOfEntries: "let x: string | undefined = undefined;\nfor (const [k, v] of new Map<string, number>([[\"a\", 1], [\"b\", 2]])) x = `${k}${v}`;\nresult.emit(x ?? \"none\");",
  forOfIndex: "let x: number | undefined = undefined;\nfor (const [i, v] of ns.entries()) if (v === 2) x = i;\nresult.emit(x ?? -1);",
  asBoolean: "let x = false as boolean;\nns.forEach(v => { x = true; });\nresult.emit(x);\nif (x) result.emit({ x });\nresult.emit(`${x}`);",
  asLiterals: "let x = \"a\" as \"a\" | \"b\";\nns.forEach(v => { x = \"b\"; });\nresult.emit(x);\nresult.emit(x === \"a\" ? 1 : 2);",
  asNumberOrString: "let x = 0 as number | string;\nns.forEach(v => { x = `s${v}`; });\nresult.emit(x);",
  asObject: "let x = undefined as { n: number } | undefined;\nns.forEach(v => { x = { n: v }; });\nresult.emit(x === undefined ? -1 : x.n);\nif (x !== undefined) result.emit(x.n);\nresult.emit(x?.n ?? -1);",
  asNullObject: "let x = null as { n: number } | null;\nns.forEach(v => { x = { n: v }; });\nresult.emit(x === null ? -1 : x.n);",
  asReset: "let x = undefined as number | undefined;\nfor (const n of ns) { x = undefined as number | undefined; [n].forEach(v => { x = v; }); result.emit(x ?? -1); }",
  asProperty: "const s: { last: number | undefined } = { last: 5 };\ns.last = undefined as number | undefined;\nns.forEach(v => { s.last = v; });\nresult.emit(s.last ?? -1);",
  asField: "class C { last: number | undefined = undefined; ok = false;\n  add(v: number): void { this.last = v; this.ok = true; }\n  run(): void { this.last = undefined as number | undefined; this.ok = false as boolean; this.add(4); result.emit(this.last ?? -1); result.emit(this.ok); } }\nnew C().run();",
  readByFunction: "let x: number | undefined = undefined;\nns.forEach(v => { x = v; });\nconst now = (): number | undefined => x;\nresult.emit(now() ?? -1);\nconst y = now();\nif (y !== undefined) result.emit(y + 1);",
  propertyByFunction: "const s: { last: number | null } = { last: 5 };\ns.last = null;\nns.forEach(v => { s.last = v; });\nconst now = (): number | null => s.last;\nresult.emit(now() ?? -1);",
  forOfReset: "let x: number | undefined = undefined;\nfor (const n of ns) { x = undefined; for (const v of [n]) x = v; result.emit(x ?? -1); }",
  conditionNamed: "let x: number | undefined = ns.length > 9 ? 1 : undefined;\nconst unset = x === undefined;\nif (unset) { ns.forEach(v => { x = v; }); result.emit(x ?? -1); }",
  conditionNamedNumber: "let n = ns.length - 2;\nconst none = n === 0;\nif (none) { ns.forEach(v => { n += v; }); result.emit(n); }",
  conditionNamedField: "class C { cur: string | null = null;\n  next(): void { this.cur = \"a\"; }\n  run(): string { const none = this.cur === null; if (none) { this.next(); return this.cur ?? \"none\"; } return \"had\"; } }\nresult.emit(new C().run());",
  lengthLess: "const out: number[] = [];\nif (out.length < 1) { ns.forEach(v => { out.push(v); }); result.emit(out.length); if (out.length > 0) result.emit(\"some\"); }",
  sizeLess: "const m = new Map<string, number>();\nif (m.size < 1) { m.set(\"a\", 1); result.emit(m.size); }",
  object: "const s: { x: number | undefined } = { x: undefined };\nns.forEach(v => { s.x = v; });\nresult.emit(s.x ?? -1);",
  returned: "const last = (): number | undefined => { let y: number | undefined = undefined; for (const v of ns) y = v; return y; };\nresult.emit(last() ?? -1);",
};
export function closureForms() {
  const set = new Programs();
  for (const [k, s] of Object.entries(forms)) set.add(`form:${k}`, H + s + "\n");
  for (const [k, s] of Object.entries(forms)) if (!/class|function/.test(s)) set.add(`form:${k}|function`, `${H}function main(): void {\n${s}\n}\nmain();\n`);
  for (const [k, s] of Object.entries(rewrites)) { set.add(`rewrite:${k}`, H + s + "\n"); set.add(`rewrite:${k}|function`, `${H}function main(): void {\n${s}\n}\nmain();\n`); }
  return set.list;
}
