// Two forms of the language on one value, since Caldril's faults now sit where two forms meet: each program takes a value from
// one form, carries it through a second and reads it with a third, at the top, in a function, a callback, a method or an
// async function. What Caldril intends to differ is left out: keys that look like integers, members that a type does not name,
// private members, an element written past the end of a list, and console.log of contents, which Caldril writes in a format of its own.
import { contexts, Programs } from "./node.mjs";

const CONTEXTS = Object.keys(contexts);
const NS = `const ns: number[] = [1, 2];\n`;

// ---- a variable that takes values of several types ----------------------------------------------------------------

/** Two values of different types, the type of either, and reads that suit both. */
const variants = {
  members: { A: "{ a: 1 }", B: `{ b: "t" }`, T: "{ a: number } | { b: string }", reads: { in: x => `"a" in ${x}`, inArm: x => `"a" in ${x} ? ${x}.a : ${x}.b`, inNot: x => `!("b" in ${x})`, inAnd: x => `"a" in ${x} && ${x}.a === 1`, keys: x => `Object.keys(${x}).join()`, spread: x => `"a" in { ...${x} }` } },
  shared: { A: `{ a: 1, c: true }`, B: `{ a: "t" }`, T: "{ a: number; c: boolean } | { a: string }", reads: { member: x => `${x}.a`, in: x => `"c" in ${x}`, inArm: x => `"c" in ${x} ? String(${x}.a) : ${x}.a`, typeofMember: x => `typeof ${x}.a`, pattern: x => `(({ a }) => a)(${x})`, template: x => `\`\${${x}.a}\`` } },
  tagged: { A: `{ k: "n" as const, n: 4 }`, B: `{ k: "s" as const, s: "t" }`, T: `{ k: "n"; n: number } | { k: "s"; s: string }`, reads: { tag: x => `${x}.k`, arm: x => `${x}.k === "n" ? ${x}.n : ${x}.s.length`, not: x => `${x}.k !== "s" && ${x}.n > 3`, in: x => `"s" in ${x} ? ${x}.s : ${x}.n`, values: x => `Object.values(${x}).join()`, spread: x => `({ ...${x}, z: 1 }).k` } },
  nested: { A: "{ i: { n: 4 } }", B: "{ i: null }", T: "{ i: { n: number } | null }", reads: { chain: x => `${x}.i?.n ?? -1`, isNull: x => `${x}.i === null`, arm: x => `${x}.i !== null ? ${x}.i.n + 1 : 0`, spread: x => `({ ...${x} }).i === null`, pattern: x => `(({ i }) => i?.n ?? 0)(${x})` } },
  numberText: { A: "4", B: `"t"`, T: "number | string", reads: { typeof: x => `typeof ${x}`, arm: x => `typeof ${x} === "number" ? ${x} + 1 : ${x}.length`, template: x => `\`\${${x}}\``, equal: x => `${x} === 4`, element: x => `[${x}, 1].length`, text: x => `String(${x}).padStart(3, "0")` } },
  absent: { A: "4", B: "undefined", T: "number | undefined", reads: { nullish: x => `${x} ?? -1`, equal: x => `${x} === undefined`, loose: x => `${x} == null`, typeof: x => `typeof ${x}`, arm: x => `${x} !== undefined ? ${x} * 2 : 0`, text: x => `String(${x})` } },
  nullable: { A: "{ n: 4 }", B: "null", T: "{ n: number } | null", reads: { chain: x => `${x}?.n ?? -1`, equal: x => `${x} === null`, truthy: x => `${x} ? ${x}.n : 0`, typeof: x => `typeof ${x}`, spread: x => `({ n: 0, ...${x} }).n`, arm: x => `${x} !== null && ${x}.n > 3` } },
  listText: { A: "[1, 2, 3]", B: `"t"`, T: "number[] | string", reads: { length: x => `${x}.length`, arm: x => `typeof ${x} === "string" ? ${x} : ${x}.join("+")`, isArray: x => `Array.isArray(${x})`, first: x => `${x}[0]`, at: x => `${x}.at(-1) ?? "none"`, spread: x => `[...${x}].length` } },
  lists: { A: "[1, 2, 3]", B: `["t"]`, T: "number[] | string[]", reads: { length: x => `${x}.length`, join: x => `${x}.join()`, first: x => `${x}[0]`, spread: x => `[...${x}].length`, typeofFirst: x => `typeof ${x}[0]`, loop: x => `(() => { let n = 0; for (const e of ${x}) n += String(e).length; return n; })()` } },
  collections: { A: `new Map([["a", 1]])`, B: `new Set(["a", "b"])`, T: "Map<string, number> | Set<string>", reads: { size: x => `${x}.size`, has: x => `${x}.has("b")`, instance: x => `${x} instanceof Map ? ${x}.get("a") ?? 0 : -1`, keys: x => `[...${x}.keys()].join()` } },
  instances: { A: "new Left()", B: "new Right()", T: "Left | Right", pre: `class Left { a = 1; say(): string { return "left"; } }\nclass Right { b = "t"; say(): string { return "right"; } }\n`, reads: { instance: x => `${x} instanceof Left`, arm: x => `${x} instanceof Left ? ${x}.a : ${x}.b`, in: x => `"a" in ${x}`, method: x => `${x}.say()`, inArm: x => `"b" in ${x} ? ${x}.b : ${x}.a` } },
  functions: { A: "((x: number): number => x + 1)", B: "((x: number): string => `s${x}`)", T: "((x: number) => number) | ((x: number) => string)", reads: { call: x => `${x}(3)`, typeofResult: x => `typeof ${x}(3)`, typeof: x => `typeof ${x}`, template: x => `\`\${${x}(1)}\`` } },
  flags: { A: "true", B: `"t"`, T: "boolean | string", reads: { equal: x => `${x} === true`, arm: x => `typeof ${x} === "boolean" ? !${x} : ${x}.length`, text: x => `String(${x})`, element: x => `[${x}].length` } },
  tuples: { A: `["n", 4] as [string, number]`, B: `["s", "t"] as [string, string]`, T: "[string, number] | [string, string]", reads: { first: x => `${x}[0]`, second: x => `${x}[1]`, pattern: x => `(([k, v]) => k + String(v))(${x})`, typeofSecond: x => `typeof ${x}[1]`, join: x => `${x}.join("-")` } },
};
/** How v comes to hold A (c) or B. Those without a type are what TypeScript follows by itself; it follows none into a function. */
const untyped = {
  branches: (A, B) => `let v;\nif (c) v = ${A}; else v = ${B};`,
  overwritten: (A, B) => `let v;\nv = ${B};\nif (c) v = ${A};`,
  switched: (A, B) => `let v;\nswitch (c) { case true: v = ${A}; break; default: v = ${B}; }`,
  looped: (A, B) => `let v;\nv = ${B};\nfor (const n of ns) { if (c && n > 1) v = ${A}; }`,
  loopedBoth: (A, B) => `let v;\nv = ${A};\nfor (const n of ns) { if (c === n > 1) v = ${A}; else v = ${B}; }`,
  caught: (A, B) => `let v;\ntry { if (c) throw new Error("x"); v = ${B}; } catch (e) { v = ${A}; }`,
  conditional: (A, B) => `let v;\nv = c ? ${A} : ${B};`,
  inferred: (A, B) => `const v = c ? ${A} : ${B};`,
  twice: (A, B) => `let v;\nv = ${A};\nconst early = v;\nif (!c) v = ${B};\nresult.emit(typeof early);`,
};
const typed = {
  declared: (A, B, T) => `let v: ${T};\nif (c) v = ${A}; else v = ${B};`,
  called: (A, B, T) => `let v = ${B} as ${T};\nfunction change(): void { v = ${A}; }\nif (c) change();`,
  inCallback: (A, B, T) => `let v = ${B} as ${T};\nns.forEach(n => { if (c && n > 1) v = ${A}; });`,
  byClosure: (A, B, T) => `let v = ${A} as ${T};\nconst put = (x: ${T}): void => { v = x; };\nif (!c) put(${B});`,
  parameter: (A, B, T) => `const pick = (x: ${T}, y: ${T}): ${T} => { if (!c) x = y; return x; };\nconst v = pick(${A}, ${B});`,
  member: (A, B, T) => `const held: { v: ${T} } = { v: ${B} };\nconst change = (): void => { held.v = ${A}; };\nif (c) change();\nconst v = held.v;`,
};
/** How the value goes from v to where it is read. */
const carries = {
  direct: () => ["", "v"], constant: () => ["const w = v;", "w"], variable: () => ["let w = v;", "w"], twice: () => ["const u = v;\nconst w = u;", "w"], element: () => ["const w = [v][0];", "w"], elementRead: () => ["const ws = [v];", "ws[0]"],
  member: () => ["const o = { h: v };", "o.h"], memberCopy: () => ["const o = { h: v };\nconst w = o.h;", "w"], pattern: () => ["const { h: w } = { h: v };", "w"], listPattern: () => ["const [w] = [v];", "w"],
  generic: () => ["function same<X>(x: X): X { return x; }\nconst w = same(v);", "w"], genericCopy: () => ["function copy<X>(x: X): X { let y = x; const touch = (): void => { y = x; }; touch(); return y; }\nconst w = copy(v);", "w"],
  genericList: () => ["function first<X>(xs: X[]): X { const [y] = xs; return y; }\nconst w = first([v]);", "w"], argument: T => [`const take = (x: ${T}): ${T} => x;\nconst w = take(v);`, "w"], widened: T => [`const w: ${T} = v;`, "w"],
  collection: () => [`const m = new Map([["k", v]]);\nconst w = [...m.values()][0];`, "w"], conditional: () => ["const w = ns.length > 0 ? v : v;", "w"], awaited: () => ["const w = await Promise.resolve(v);", "w"], filtered: () => ["const w = [v].filter(() => true)[0];", "w"],
  yielded: () => ["function* only<X>(x: X): Generator<X> { yield x; }\nconst [w] = [...only(v)];", "w"], reduced: () => ["const w = [v, v].reduce((x, y) => y);", "w"], tuple: () => ["const pair: [number, typeof v] = [1, v];\nconst [, w] = pair;", "w"], together: () => ["const [, w] = await Promise.all([1, v]);", "w"],
  optional: () => ["let q: typeof v | undefined;\nq ??= v;\nconst w = q;", "w"], classField: () => ["class Held<X> { constructor(readonly x: X) {} get(): X { return this.x; } }\nconst w = new Held(v).get();", "w"], overloaded: () => ["function over<X>(x: X): X;\nfunction over<X>(x: X, y: number): X;\nfunction over<X>(x: X, y?: number): X { return x; }\nconst w = over(v, 1);", "w"],
  defaulted: () => ["const w = [v].find(() => false) ?? v;", "w"], parameterDefault: () => ["const w = ((x: typeof v = v) => x)();", "w"], dictionary: () => ["const box: Record<string, typeof v> = { k: v };\nconst w = box[\"k\"];", "w"],
  read: () => [null, "x"], readTyped: T => [T, "x"],
};
function joined(variant, source, carry, read, taken) {
  const { A, B, T, pre = "", reads } = variants[variant], [before, x] = carries[carry](T), way = (untyped[source] ?? typed[source])(A, B, T);
  const lines = carry === "read" ? `result.emit([v].map(x => ${reads[read]("x")})[0]);` : carry === "readTyped" ? `const see = (x: ${T}): string => String(${reads[read]("x")});\nresult.emit(see(v));` : `${before}${before === "" ? "" : "\n"}result.emit(${reads[read](x)});`;
  return [pre, `const c = ns.length > ${taken ? 1 : 9};\n${way}\n${lines}`];
}
async function variables(set) {
  const S = [...Object.keys(untyped), ...Object.keys(typed)], C = Object.keys(carries); let i = 0;
  const add = async (v, s, c, r, taken) => {
    const ways = c === "awaited" || c === "together" ? ["top", "async"] : CONTEXTS, where = ways[i++ % ways.length], [pre, body] = joined(v, s, c, r, taken);
    await set.addOrSkip(`let:${v}|${s}|${c}|${r}|${where}|${taken}`, `${NS}${pre}${contexts[where](body)}\n`);
  };
  for (const v of Object.keys(variants)) {
    const R = Object.keys(variants[v].reads);
    // Every source with every third way to carry it, every way with every read, and every source with every read.
    for (const [m, s] of S.entries()) for (const [n, c] of C.entries()) if ((m + n) % 3 === 0) await add(v, s, c, R[i % R.length], i % 3 === 0 ? 0 : 1);
    for (const c of C) for (const r of R) await add(v, S[(i * 7) % S.length], c, r, i % 2);
    for (const s of S) for (const r of R) await add(v, s, i % 2 === 0 ? "constant" : "direct", r, (i >> 1) & 1);
  }
}

// ---- a list that starts empty and gets values of several types ------------------------------------------------------

async function lists(set) {
  const starts = { constant: "const l = [];", assigned: "let l;\nl = [];", emptied: "let l = [];\nl = [];" };
  const fills = {
    both: (A, B) => `l.push(${A});\nl.push(${B});`, one: A => `l.push(${A});\nl.push(${A});`, loop: (A, B) => `for (const n of ns) { if (n > 1) l.push(${B}); else l.push(${A}); }`, conditional: (A, B) => `for (const n of ns) l.push(n > 1 ? ${B} : ${A});`,
    branch: (A, B) => `if (ns.length > 1) { l.push(${A}, ${B}); } else l.push(${B});`, replaced: (A, B) => `l.push(${A}, ${A});\nl[1] = ${B};`,
  };
  const uses = {
    first: r => `result.emit(${r("l[0]")});`, second: r => `result.emit(${r("l[1]")});`, copied: r => `const p = l;\nresult.emit(${r("p[1]")});`, looped: r => `for (const x of l) result.emit(${r("x")});`, mapped: r => `result.emit(l.map(x => String(${r("x")})).join());`,
    spread: r => `const p = [...l];\nresult.emit(${r("p[1]")});`, destructured: r => `const [x] = l;\nresult.emit(${r("x")});`, filtered: r => `for (const x of l.filter((_, i) => i > 0)) result.emit(${r("x")});`, generic: r => `function last<X>(xs: X[]): X { return xs[xs.length - 1]; }\nconst x = last(l);\nresult.emit(${r("x")});`,
    grown: r => `const n = l.length;\nl.push(l[0]);\nresult.emit([n, l.length]);\nresult.emit(${r("l[2]")});`, entries: r => `for (const [i, x] of l.entries()) result.emit(\`\${i}\${${r("x")}}\`);`,
  };
  let i = 0;
  for (const [vn, { A, B, pre = "", reads }] of Object.entries(variants)) for (const [sn, start] of Object.entries(starts)) for (const [fn, fill] of Object.entries(fills)) for (const [un, use] of Object.entries(uses)) {
    // Every one for the objects of two shapes, where members were once lost; a third of the others.
    if ((i++ + un.length) % 3 !== 0 && !["members", "shared", "tagged"].includes(vn)) continue;
    const R = Object.keys(reads), r = fn === "one" ? R[0] : R[i % R.length], where = CONTEXTS[i % CONTEXTS.length];
    await set.addOrSkip(`list:${vn}|${sn}|${fn}|${un}|${r}|${where}`, `${NS}${pre}${contexts[where](`${start}\n${fill(A, B)}\n${use(reads[r])}`)}\n`);
  }
}

// ---- a variable or a member that a call changes --------------------------------------------------------------------

async function changes(set) {
  const types = {
    number: ["number", "1", "5", x => `${x} + 1`], text: ["string", `"a"`, `"bcd"`, x => `${x}.length`], flag: ["boolean", "false", "true", x => `${x} ? "y" : "n"`], object: ["{ n: number }", "{ n: 1 }", "{ n: 5 }", x => `${x}.n`], list: ["number[]", "[1]", "[5, 6]", x => `${x}.join()`],
    nullable: ["string | null", "null", `"b"`, x => `${x} ?? "none"`], absent: ["number | undefined", "undefined", "5", x => `(x => x === undefined ? "none" : x + 1)(${x})`], union: ["number | string", "1", `"b"`, x => `(x => typeof x === "string" ? x.length + 10 : x)(${x})`], tagged: [`{ k: 1; n: number } | { k: 2; s: string }`, "{ k: 1, n: 4 }", `{ k: 2, s: "t" }`, x => `(x => x.k === 1 ? x.n : x.s)(${x})`], map: ["Map<string, number>", "new Map()", `new Map([["a", 1]])`, x => `${x}.size`],
  };
  const changers = {
    declared: [(T, b) => `function change(): void { v = ${b}; }`, "change();"], arrow: [(T, b) => `const change = (): void => { v = ${b}; };`, "change();"], given: [T => `const change = (x: ${T}): void => { v = x; };`, "change(b);"], returned: [(T, b) => `const change = (): number => { v = ${b}; return 1; };`, "const did = change();"],
    callback: [() => "", "[1].forEach(() => { v = b; });"], nested: [() => `const change = (): void => { const inner = (): void => { v = b; }; inner(); };`, "change();"], object: [() => `const o = { change(): void { v = b; } };`, "o.change();"], setter: [T => `const o = { get v(): ${T} { return v; }, set v(x: ${T}) { v = x; } };`, "o.v = b;"],
    awaited: [() => `const change = async (): Promise<void> => { await Promise.resolve(); v = b; };`, "await change();"], conditional: [() => `const change = (): boolean => { v = b; return true; };`, "if (ns.length > 5 || change()) result.emit(\"changed\");"],
  };
  const reads = {
    direct: r => `result.emit(${r("v")});`, constant: r => `const w = v;\nresult.emit(${r("w")});`, generic: r => `function same<X>(x: X): X { return x; }\nresult.emit(${r("same(v)")});`, genericCopy: r => `function copy<X>(x: X): X { let y = x; const w = y; return w; }\nconst w = copy(v);\nresult.emit(${r("w")});`,
    before: r => `result.emit(${r("early")});\nresult.emit(${r("v")});`, element: r => `const w = [early, v];\nresult.emit(${r("w[0]")});\nresult.emit(${r("w[1]")});`, member: r => `const o2 = { v };\nresult.emit(${r("o2.v")});`, closure: r => `const read = () => v;\nresult.emit(${r("read()")});`, compared: r => `result.emit(v === early);\nresult.emit(v === b);\nresult.emit(${r("v")});`, again: r => `const w = v;\nv = early;\nresult.emit(${r("w")});\nresult.emit(${r("v")});`,
  };
  let i = 0;
  for (const [tn, [T, a, b, r]] of Object.entries(types)) for (const [cn, [make, call]] of Object.entries(changers)) for (const [rn, read] of Object.entries(reads)) {
    const ways = cn === "awaited" ? ["top", "async"] : CONTEXTS, where = ways[i++ % ways.length];
    await set.addOrSkip(`change:${tn}|${cn}|${rn}|${where}`, `${NS}${contexts[where](`${["flag", "nullable", "absent", "union", "tagged"].includes(tn) ? `const b = ${b} as ${T};\nlet v = ${a} as ${T};` : `const b: ${T} = ${b};\nlet v: ${T} = ${a};`}\nconst early = v;\n${make(T, "b")}\n${call}\n${read(r)}`.replace(/\n\n/g, "\n"))}\n`);
  }
  // The same in generic code, where the variable's type is a parameter's.
  const bodies = {
    call: "let v = a; const put = (): void => { v = b; }; put(); return v;", constant: "let v = a; const put = (): void => { v = b; }; put(); const w = v; return w;", callback: "let v = a; [1].forEach(() => { v = b; }); const w = v; return w;", element: "let v = a; const put = (): void => { v = b; }; put(); const [w] = [v]; return w;", member: "const o = { v: a }; const put = (): void => { o.v = b; }; put(); const w = o.v; return w;",
    both: "let v = a; const put = (x: X): void => { v = x; }; put(b); const w = v; put(a); return w;", loop: "let v = a; for (const x of [a, b]) v = x; const w = v; return w;", argument: "const put = (x: X): X => { x = b; return x; }; const w = put(a); return w;", nullable: "let v: X | null = null; const put = (): void => { v = b; }; put(); const w = v; return w ?? a;", absent: "let v: X | undefined; const put = (): void => { v = b; }; put(); const w = v; return w === undefined ? a : w;", list: "const l: X[] = []; const put = (): void => { l.push(b); }; put(); const w = l[0]; return w;", inner: "let v = a; function put<Y>(y: Y): Y { v = b; return y; } put(1); const w = v; return w;",
  };
  for (const [tn, [T, a, b, r]] of Object.entries(types)) for (const [bn, body] of Object.entries(bodies)) for (const given of ["", `<${T}>`]) {
    const where = CONTEXTS[i++ % CONTEXTS.length];
    await set.addOrSkip(`change:generic|${tn}|${bn}|${given === "" ? "inferred" : "given"}|${where}`, `${NS}function f<X>(a: X, b: X): X { ${body} }\n${contexts[where](`const a = ${a} as ${T};\nconst b = ${b} as ${T};\nconst got = f${given}(a, b);\nresult.emit(${r("got")});`)}\n`);
  }
  // A narrowed member changed in place, with and without a closure that writes the variable.
  for (const op of ["v.n++;", "v.n += 2;", "++v.n;", "v.n -= 1;", "v.n = v.n * 2;", "v.n ??= 3;"]) for (const [wn, writer] of Object.entries({ none: "", closure: "const put = (): void => { v = u; };\nput();", callback: "ns.forEach(() => { v = u; });" })) for (const [dn, d] of Object.entries({ declared: "let v: U = u;", open: "let v = u as U;", constant: "const v: U = u;" })) for (const guard of ["v.k === 1", `"n" in v`]) {
    if (dn === "constant" && wn !== "none") continue;
    const where = CONTEXTS[i++ % CONTEXTS.length];
    await set.addOrSkip(`change:member|${op}|${wn}|${dn}|${guard}|${where}`, `${NS}type U = { k: 1; n: number } | { k: 2; s: string };\n${contexts[where](`const u = ([{ k: 1, n: 4 }] as U[])[0];\n${d}\n${writer}${writer === "" ? "" : "\n"}if (${guard}) { ${op} result.emit(v.n); }\nresult.emit(u === v);`)}\n`);
  }
}

// ---- a type guard, in generic code too, over types with optional members ----------------------------------------------

async function guards(set) {
  const types = {
    optional: ["{ a: number; b?: string }", ["{ a: 1 }", `{ a: 2, b: "t" }`, "{ a: 3, b: undefined }"], x => `\`\${${x}.a}\${${x}.b ?? "-"}\``], allOptional: ["{ a?: number; b?: string }", ["{ b: undefined }", "{ a: 1 }", `{ a: 2, b: "t" }`], x => `\`\${${x}.a ?? 0}\${${x}.b ?? "-"}\``], inner: ["{ i: { n?: number } }", ["{ i: { n: 1 } }", "{ i: { n: undefined } }", "{ i: { n: 2 } }"], x => `${x}.i.n ?? -1`],
    nullable: ["{ a: number; b: string | null }", ["{ a: 1, b: null }", `{ a: 2, b: "t" }`], x => `\`\${${x}.a}\${${x}.b ?? "-"}\``], method: ["{ name: string; run?: () => number }", [`{ name: "x" }`, `{ name: "y", run: () => 5 }`], x => `\`\${${x}.name}\${${x}.run?.() ?? 0}\``], tagged: [`{ k: "n"; n?: number } | { k: "s"; s: string }`, [`{ k: "n" }`, `{ k: "s", s: "t" }`, `{ k: "n", n: 4 }`], x => `${x}.k === "n" ? ${x}.n ?? -1 : ${x}.s`],
    required: ["{ a: number }", ["{ a: 1 }", "{ a: 2 }"], x => `${x}.a`], number: ["number", ["0", "7"], x => `${x} + 1`], text: ["string", [`""`, `"t"`], x => `${x} + "!"`], list: ["{ xs?: number[] }", ["{ xs: [1, 2] }", "{ xs: undefined }"], x => `${x}.xs?.length ?? -1`], instance: ["Made", ["new Made()", `new Made("t")`], x => `\`\${${x}.a}\${${x}.b ?? "-"}\``],
  };
  // How a guard is written, and the generic or plain code that asks it. xs holds each value and what is absent.
  const tests = {
    declared: "function ok<X>(x: X | null | undefined): x is X { return x !== null && x !== undefined; }", loose: "function ok<X>(x: X | null | undefined): x is X { return x != null; }", arrow: "const ok = <X,>(x: X | null | undefined): x is X => x !== undefined && x !== null;", nonNullable: "function ok<X>(x: X): x is NonNullable<X> { return x !== null && x !== undefined; }",
  };
  const asks = {
    filter: "const kept = xs.filter(x => ok(x));", passed: "const kept = xs.filter(ok);", loop: "const kept: T[] = [];\nfor (const x of xs) if (ok(x)) kept.push(x);", early: "const kept: T[] = [];\nfor (const x of xs) { if (!ok(x)) continue; kept.push(x); }", found: "const one = xs.find(x => ok(x));\nconst kept = one != null ? [one] : [];", chosen: "const kept = xs.flatMap(x => ok(x) ? [x] : []);", mapped: "const kept: T[] = xs.map(x => ok(x) ? x : first);",
    genericLoop: "function keep<X>(all: (X | null | undefined)[]): X[] { const out: X[] = []; for (const x of all) if (ok(x)) out.push(x); return out; }\nconst kept = keep(xs);", genericFilter: "function keep<X>(all: (X | null | undefined)[]): X[] { return all.filter((x): x is X => x !== null && x !== undefined); }\nconst kept = keep(xs);", genericFirst: "function some<X>(all: (X | null | undefined)[], other: X): X { for (const x of all) { if (ok(x)) return x; } return other; }\nconst kept = [some(xs, first)];", genericCopy: "function keep<X>(x: X | null | undefined, other: X): X { let y = x; if (!ok(y)) y = other; return y; }\nconst kept = xs.map(x => keep(x, first));", genericSplit: "function split<X>(all: (X | null | undefined)[]): [X[], number] { const yes: X[] = []; let no = 0; for (const x of all) { if (ok(x)) yes.push(x); else no++; } return [yes, no]; }\nconst [kept, none] = split(xs);\nresult.emit(none);", genericClass: "class Kept<X> { readonly all: X[] = []; add(x: X | null | undefined): this { if (ok(x)) this.all.push(x); return this; } }\nconst box = new Kept<T>();\nfor (const x of xs) box.add(x);\nconst kept = box.all;", genericMember: "function open<X>(x: { v?: X }, other: X): X { return ok(x.v) ? x.v : other; }\nconst kept: T[] = [open({ v: first }, first), open({}, first)];",
  };
  const made = "class Made { a = 1; b?: string; constructor(b?: string) { this.b = b; } }\n"; let i = 0;
  for (const [tn, [T, values, show]] of Object.entries(types)) for (const [gn, guard] of Object.entries(tests)) for (const [an, ask] of Object.entries(asks)) {
    const where = CONTEXTS[i++ % CONTEXTS.length];
    await set.addOrSkip(`guard:${tn}|${gn}|${an}|${where}`, `${NS}${T === "Made" ? made : ""}type T = ${T};\n${guard}\n${contexts[where](`const first: T = ${values[0]};\nconst xs: (T | null | undefined)[] = [undefined, ${values.join(", ")}, null];\n${ask}\nfor (const x of kept) result.emit(${show("x")});`)}\n`);
  }
  // A guard that says a member is there, over any type that may lack it.
  const narrowing = {
    member: "function has<X extends { b?: string }>(x: X): x is X & { b: string } { return x.b !== undefined; }", arrow: "const has = <X extends { b?: string }>(x: X): x is X & { b: string } => typeof x.b === \"string\";", required: "function has<X extends { b?: string }>(x: X): x is X & Required<Pick<X, \"b\">> { return x.b !== undefined; }", plain: "function has(x: T): x is T & { b: string } { return x.b !== undefined; }", nullable: "function has<X extends { b?: string | null }>(x: X): x is X & { b: string } { return x.b != null; }",
  };
  const readers = {
    filter: "result.emit(xs.filter(x => has(x)).map(x => x.a ?? 0).join());", loop: "for (const x of xs) if (has(x)) result.emit(x.b.length);", arm: "result.emit(xs.map(x => has(x) ? x.b : \"-\").join());", early: "for (const x of xs) { if (!has(x)) { result.emit(\"none\"); continue; } result.emit(x.b); }", generic: "function texts<X extends { b?: string }>(all: X[]): string[] { const out: string[] = []; for (const x of all) out.push(x.b !== undefined ? x.b : \"-\"); return out; }\nresult.emit(texts(xs).join());", copied: "const x = xs[1];\nconst y = x;\nif (has(y)) result.emit(y.b + String(y.a ?? 0)); else result.emit(\"none\");", counted: "result.emit([xs.some(x => has(x)), xs.every(x => has(x)), xs.findIndex(x => has(x))]);",
  };
  for (const tn of ["optional", "allOptional", "instance"]) for (const [nn, guard] of Object.entries(narrowing)) for (const [rn, read] of Object.entries(readers)) for (const n of [0, 3]) {
    const [T, values] = types[tn], where = CONTEXTS[(i++ + n) % CONTEXTS.length];
    await set.addOrSkip(`guard:${tn}|has-${nn}|${rn}|${where}`, `${NS}${T === "Made" ? made : ""}type T = ${T};\n${guard}\n${contexts[where](`const xs: T[] = [${values.join(", ")}];\n${read}`)}\n`);
  }
}

// ---- what stands in for an object that may be missing -------------------------------------------------------------

async function fallbacks(set) {
  // The member read: its type, a value, and the default that a pattern gives where it is missing.
  const members = { number: ["number", "7", "3"], flag: ["boolean", "true", "true"], text: ["string", `"t"`, `"none"`], nullable: ["string | null", "null", `"none"`], list: ["number[]", "[1]", "[4, 5]"], union: ["number | string", `"u"`, "3"], object: ["{ i: number }", "{ i: 7 }", "{ i: 3 }"] };
  // Where the object comes from, there (h) and missing; R is its type, V one of it.
  const sources = {
    item: h => [`const d: Record<string, R> = {};${h ? `\nd["q"] = V;` : ""}`, `d["q"]`], listItem: h => [`const xs: R[] = [${h ? "V" : ""}];`, "xs[0]"], at: h => [`const xs: R[] = [${h ? "V" : ""}];`, "xs.at(0)"], found: h => [`const xs: R[] = [V];`, `xs.find(() => ${h})`], popped: h => [`const xs: R[] = [${h ? "V" : ""}];`, "xs.pop()"], got: h => [`const m = new Map<string, R>(${h ? `[["q", V]]` : ""});`, `m.get("q")`],
    optional: h => [`const o: { p?: R } = {${h ? " p: V " : ""}};`, "o.p"], nested: h => [`const o: { i?: { p: R } } = {${h ? " i: { p: V } " : ""}};`, "o.i?.p"], variable: h => [`const v = ${h ? "V" : "undefined"} as R | undefined;`, "v"], nullable: h => [`const v = ${h ? "V" : "null"} as R | null;`, "v"], called: h => [`const get = (): R | undefined => ${h ? "(V)" : "undefined"};`, "get()"], parameter: h => [`const pass = (x?: R): R | undefined => x;`, `pass(${h ? "V" : ""})`], nestedItem: h => [`const d: Record<string, Record<string, R>> = { a: {${h ? ` q: V ` : ""}} };`, `d["a"]["q"]`], itemMember: h => [`const d: Record<string, { p?: R }> = { a: {${h ? " p: V " : ""}} };`, `d["a"].p`],
  };
  const others = { empty: "{}", partial: `{ k: "z" }`, full: "{ n: DEFAULT, k: \"z\" }" };
  const reads = {
    pattern: (x, D) => `const { n = ${D} } = ${x};\nresult.emit([JSON.stringify(n)]);`, patternTwo: (x, D) => `const { k = "-", n = ${D} } = ${x};\nresult.emit([k, JSON.stringify(n)]);`, inside: x => `result.emit("n" in (${x}));`, spread: (x, D) => `const y = { n: ${D}, ...(${x}) };\nresult.emit([JSON.stringify(y.n)]);`, partial: (x, D) => `const y: Partial<R> = ${x};\nresult.emit([JSON.stringify(y.n ?? ${D}), "n" in y]);`, optionalType: x => `const y: { n?: N; k?: string } = ${x};\nresult.emit([y.n === undefined, y.k ?? "-"]);`,
    argument: (x, D) => `const show = ({ n = ${D} }: Partial<R>): string => JSON.stringify(n);\nresult.emit(show(${x}));`, constant: (x, D) => `const y = ${x};\nconst { n = ${D} } = y;\nresult.emit([JSON.stringify(n)]);`, listed: (x, D) => `for (const { n = ${D} } of [${x}]) result.emit([JSON.stringify(n)]);`, assigned: (x, D) => `let n: N;\n({ n = ${D} } = ${x});\nresult.emit([JSON.stringify(n)]);`,
  };
  const M = Object.keys(members); let i = 0;
  for (const [sn, source] of Object.entries(sources)) for (const [on, other] of Object.entries(others)) for (const [opn, op] of [["nullish", "??"], ["or", "||"]]) for (const [rn, read] of Object.entries(reads)) for (const there of [false, true]) {
    // TypeScript refuses these two itself: a member always overwritten, and one read of a union that lacks it.
    const indexed = /^(item|listItem|nestedItem)$/.test(sn);
    if (rn === "spread" && (indexed || on !== "empty") || rn === "constant" && on !== "full" && !indexed) continue;
    // Every member where the object is missing and the literal lacks members; one where it is there, or the literal has all.
    for (const mn of there || on === "full" ? [M[i++ % M.length]] : [M[i++ % M.length], M[(i + 2) % M.length]]) {
      const [N, value, D] = members[mn], V = `{ n: ${value}, k: "there" }`, [make, x] = source(there), where = CONTEXTS[i % CONTEXTS.length];
      const type = `type N = ${N};\ntype R = { n: N; k: string };\n`;
      await set.addOrSkip(`fallback:${sn}|${opn}|${on}|${rn}|${mn}|${there ? "there" : "missing"}|${where}`, `${NS}${type}${contexts[where](`${make.replaceAll("V", () => V)}\n${read(`${x.replaceAll("V", () => V)} ${op} ${other.replace("DEFAULT", () => D)}`, D)}`)}\n`);
    }
  }
  // The form that is right: the member asked for, not the object replaced.
  for (const [sn, source] of Object.entries(sources)) for (const [mn, [N, value, D]] of Object.entries(members)) for (const there of [false, true]) {
    const V = `{ n: ${value}, k: "there" }`, [make, x] = source(there), where = CONTEXTS[i++ % CONTEXTS.length];
    await set.addOrSkip(`fallback:${sn}|member|${mn}|${there ? "there" : "missing"}|${where}`, `${NS}type N = ${N};\ntype R = { n: N; k: string };\n${contexts[where](`${make.replaceAll("V", () => V)}\nresult.emit([JSON.stringify(${x.replaceAll("V", () => V)}?.n ?? ${D})]);`)}\n`);
  }
}

// ---- an object from one form, used by another ----------------------------------------------------------------------

async function objects(set) {
  // Each gives o, with the members a: number, b: string and, where O says so, c?: boolean.
  const O = "interface O { a: number; b: string; c?: boolean }\n";
  const sources = {
    literal: `const o: O = { a: 1, b: "t" };`, withOptional: `const o: O = { a: 1, b: "t", c: true };`, undefinedOptional: `const o: O = { a: 1, b: "t", c: undefined };`, untypedLiteral: `const o = { a: 1, b: "t" };`, readonly: `const o: Readonly<O> = { a: 1, b: "t" };`, asConst: `const o = { a: 1, b: "t" } as const;`,
    getter: `let reads = 0;\nconst o = { get a(): number { return ++reads; }, b: "t" };`, accessors: `let kept = 1;\nconst o = { get a(): number { return kept; }, set a(x: number) { kept = x * 2; }, b: "t" };`, thisGetter: `const o = { b: "t", get a(): number { return this.b.length; } };`,
    instance: `class Made { a = 1; b = "t"; }\nconst o = new Made();`, derived: `class Base { a = 1; }\nclass Made extends Base { b: string; constructor(b: string) { const text = b + "!"; if (text.length > 9) throw new Error("long"); super(); this.b = text; } }\nconst o = new Made("t");`, parameter: `class Made { b = "t"; constructor(public a: number) {} }\nconst o = new Made(1);`,
    rest: `const { z, ...o } = { z: 0, a: 1, b: "t" };`, restTyped: `const all: O & { z: number } = { z: 0, a: 1, b: "t", c: true };\nconst { z, ...o } = all;`, spread: `const o = { ...{ a: 0, b: "t" }, ...{ a: 1 } };`, spreadGetter: `const o = { ...{ get a(): number { return 1; } }, b: "t" };`, spreadInstance: `class Made { a = 1; b = "t"; }\nconst o = { ...new Made() };`, spreadConditional: `const o = { a: 1, b: "t", ...(ns.length > 1 ? { c: true } : {}) };`,
    evolved: `let o;\nif (ns.length > 1) o = { a: 1, b: "t" }; else o = { a: 2, b: "u" };`, chosen: `const o = ns.length > 1 ? { a: 1, b: "t" } : { a: 2, b: "u" };`, defaulted: `const none = null as O | null;\nconst o = none ?? { a: 1, b: "t" };`, generic: `function same<X extends O>(x: X): X { return x; }\nconst o = same({ a: 1, b: "t" });`, partial: `const part: Partial<O> = { a: 1 };\nconst o: O = { b: "t", a: 0, ...part };`, picked: `const all = { a: 1, b: "t", d: 4 };\nconst o: Pick<typeof all, "a" | "b"> = { a: all.a, b: all.b };`,
    fromList: `const o = [{ a: 1, b: "t" }].values().next().value!;`, fromMap: `const o = new Map([["k", { a: 1, b: "t" }]]).get("k")!;`, found: `const o = [{ a: 1, b: "t" }].find(x => x.a === 1)!;`, awaited: `const o = await Promise.resolve({ a: 1, b: "t" });`, returned: `const make = (a = 1, b?: string): O => ({ a, b: b ?? "t" });\nconst o = make();`, pattern: `const { inner: o } = { inner: { a: 1, b: "t" } };`,
    omitted: `interface Whole { a: number; b: string; z: number }\nconst o: Omit<Whole, "z"> = { b: "t", a: 1 };`, mapped: `type Open<X> = { -readonly [K in keyof X]: X[K] };\nconst o: Open<Readonly<{ a: number; b: string }>> = { a: 1, b: "t" };`, filteredKeys: `interface Whole { a: number; b: string; z: null }\ntype Kept = { [K in keyof Whole as Whole[K] extends null ? never : K]: Whole[K] };\nconst o: Kept = { a: 1, b: "t" };`, crossed: `const o: { a: number } & { b: string } = { a: 1, b: "t" };`,
    madeByOverload: `function make(a: number): { a: number; b: string };\nfunction make(a: string): string;\nfunction make(a: number | string): { a: number; b: string } | string { return typeof a === "string" ? a : { a, b: "t" }; }\nconst o = make(1);`, madeGeneric: `function make<X, Y>(a: X, b: Y) { return { a, b }; }\nconst o = make(1, "t");`, late: `const o: { a?: number; b: string } = { b: "t" };\no.a = 1;`, restOfInstance: `class Whole { z = 0; a = 1; b = "t"; }\nconst { z, ...o } = new Whole();`, restOfRest: `const { z, ...rest1 } = { z: 0, a: 1, y: 5, b: "t" };\nconst { y, ...o } = rest1;`, yielded: `function* give(): Generator<{ a: number; b: string }> { yield { a: 1, b: "t" }; }\nconst [o] = give();`,
  };
  // What is changed in the source after the copy was made must not be seen in the copy, nor the other way round.
  const shared = {
    spreadThen: ["const from = { a: 1, b: \"t\" };\nconst o = { ...from };", "from.a = 50;"], restThen: ["const from = { z: 0, a: 1, b: \"t\" };\nconst { z, ...o } = from;", "from.a = 50;"], assignedThen: ["const from = { a: 1, b: \"t\" };\nconst o = from;", "from.a = 50;"], listThen: ["const from = [{ a: 1, b: \"t\" }];\nconst [o] = [...from];", "from[0].a = 50;"], mapThen: ["const from = new Map([[\"k\", { a: 1, b: \"t\" }]]);\nconst o = from.get(\"k\")!;", "from.set(\"k\", { a: 50, b: \"u\" });"], instanceThen: ["class Made { a = 1; b = \"t\"; }\nconst from = new Made();\nconst o = { ...from };", "from.a = 50;"], getterThen: ["let n = 1;\nconst from = { get a(): number { return n; }, b: \"t\" };\nconst o = { ...from };", "n = 50;"], dictionaryThen: ["const from: Record<string, number> = { a: 1 };\nconst o: Record<string, number> = { ...from };", "from[\"a\"] = 50;"], closureThen: ["const from = { a: 1, b: \"t\" };\nconst change = (): void => { from.a = 50; };\nconst o = { ...from };", "change();"],
  };
  for (const [sn, [make, change]] of Object.entries(shared)) for (const [rn, read] of Object.entries({ after: "result.emit(o.a);", both: "const early = o.a;\nCHANGE\nresult.emit([early, o.a]);", copied: "const p = { ...o };\nCHANGE\nresult.emit([o.a, p.a]);", listed: "const l = [o, { ...o }];\nCHANGE\nresult.emit(l.map(x => x.a).join());" })) for (const where of CONTEXTS)
    await set.addOrSkip(`shared:${sn}|${rn}|${where}`, `${NS}${contexts[where](`${make}\n${read.includes("CHANGE") ? read.replace("CHANGE", change) : `${change}\n${read}`}`)}\n`);
  const uses = {
    keys: `result.emit(Object.keys(o).join());`, values: `result.emit(Object.values(o).map(x => String(x)).join());`, entries: `result.emit(Object.entries(o).map(([k, x]) => k + String(x)).join());`, entriesObject: `const back = Object.fromEntries(Object.entries(o).map(([k, x]) => [k, String(x)]));\nresult.emit(back);`, forIn: `for (const k in o) result.emit(k);`,
    inOptional: `result.emit(["a" in o, "c" in o]);`, rest: `const { a, ...others } = o;\nresult.emit([a, Object.keys(others).join()]);`, restSpread: `const { a, ...others } = o;\nconst whole = { a: a + 1, ...others };\nresult.emit([whole.a, whole.b]);`, restRename: `const { a: first, b: second, ...others } = o;\nresult.emit([first, second, Object.keys(others).length]);`,
    spreadOver: `const p = { ...o, a: 9 };\nresult.emit([p.a, p.b, Object.keys(p).join()]);`, spreadUnder: `const p = { d: 4, ...o };\nresult.emit([p.a, p.b, p.d]);`, spreadWider: `const p: { a: number | string; b: string } = { ...o, a: "nine" };\nresult.emit(p.a);`, dictionary: `const d: Record<string, unknown> = { ...o, d: 4 };\nresult.emit(Object.keys(d).join());`, dictionaryValues: `const d: Record<string, number | string | boolean | undefined> = { ...o };\nresult.emit([d["a"] ?? null, d["b"] ?? null, d["x"] === undefined]);`,
    json: `result.emit(JSON.stringify({ ...o }));`, jsonMember: `result.emit(JSON.stringify({ a: o.a, b: o.b }));`, parameter: `const show = ({ a, b = "none" }: { a: number; b?: string }): string => b + String(a);\nresult.emit(show(o));`, parameterRest: `const show = ({ a, ...others }: { a: number; b: string }): string => String(a) + others.b;\nresult.emit([o].map(show)[0]);`,
    keyed: `const read = <X, K extends keyof X>(x: X, k: K): X[K] => x[k];\nresult.emit([read(o, "a"), read(o, "b")]);`, keyList: `const wanted = ["a", "b"] as const;\nresult.emit(wanted.map(k => String(o[k])).join());`, interfaced: `interface Has { readonly a: number }\nconst has: Has = o;\nresult.emit(has.a);`, listed: `const l = [o, { a: 2, b: "u" }];\nresult.emit(l.map(x => x.a).join());`, twice: `result.emit([o.a, o.a, o.b]);`, compared: `const p = o;\nconst q = { ...o };\nresult.emit([p === o, q === p]);`, evolved: `let v;\nif (ns.length > 1) v = o; else v = null;\nconst w = v;\nresult.emit(w === null ? "none" : w.b);`, functional: `const f = (x: { a: number }, by = 1): number => x.a + by;\nresult.emit([f(o), f(o, 2)]);`, awaited: `const load = async (x: { b: string }): Promise<string> => x.b;\nresult.emit(await load(o));`,
  };
  const writes = { assign: `o.a = 5;\nresult.emit(o.a);`, add: `o.a += 5;\nresult.emit(o.a);`, count: `o.a++;\nresult.emit(o.a);`, text: `o.b += "!";\nresult.emit(o.b);`, aliased: `const p = o;\np.b = "z";\nresult.emit(o.b);`, copied: `const p = { ...o };\np.b = "z";\nresult.emit([o.b, p.b]);`, removed: `const q: { a?: number; b: string } = { ...o };\ndelete q.a;\nresult.emit([q.a ?? "gone", "a" in q, Object.keys(q).join()]);`, swapped: `const p = { a: 7, b: "z" };\n[o.a, p.a] = [p.a, o.a];\nresult.emit(p.b);` };
  let i = 0;
  for (const [sn, s] of Object.entries(sources)) for (const [un, u] of [...Object.entries(uses), ...(["readonly", "asConst", "getter", "thisGetter"].includes(sn) ? [] : Object.entries(writes))]) for (const n of [0, 1]) {
    const waits = /\bawait\b/.test(s + u), ways = waits ? ["top", "async"] : CONTEXTS, where = ways[(i++ * 3 + n) % ways.length];
    if (n === 1 && (waits || i % 2 === 0)) continue;
    await set.addOrSkip(`object:${sn}|${un}|${where}`, `${NS}${O}${contexts[where](`${s}\n${u}`)}\n`);
  }
}

// ---- a dictionary from one form, used by another -------------------------------------------------------------------

async function dictionaries(set) {
  const sources = {
    record: `const d: Record<string, number> = { a: 1, b: 2 };`, empty: `const d: Record<string, number> = {};\nd["b"] = 2;\nd["a"] = 1;`, named: `const d: { [key: string]: number; a: number } = { a: 1, b: 2 };`, optionalNamed: `const d: { [key: string]: number | undefined; a?: number } = { b: 2, a: 1 };`, keyed: `type K = "a" | "b";\nconst d: Record<K, number> = { a: 1, b: 2 };`, partial: `type K = "a" | "b" | "c";\nconst d: Partial<Record<K, number>> = { a: 1, b: 2 };`,
    enumerated: `enum K { A = "a", B = "b" }\nconst d: Record<K, number> = { [K.A]: 1, [K.B]: 2 };`, readonly: `const d: Readonly<Record<string, number>> = { a: 1, b: 2 };`, fromEntries: `const d = Object.fromEntries([["a", 1], ["b", 2]].map(([k, n]): [string, number] => [String(k), Number(n)]));`, fromMap: `const d = Object.fromEntries(new Map([["a", 1], ["b", 2]]));`, spread: `const d: Record<string, number> = { ...{ a: 1 }, ...{ b: 2 } };`, spreadRecord: `const base: Record<string, number> = { a: 0, b: 2 };\nconst d: Record<string, number> = { ...base, a: 1 };`, spreadInstance: `class Made { a = 1; b = 2; }\nconst d: Record<string, number> = { ...new Made() };`, spreadRest: `const { z, ...left } = { z: 0, a: 1, b: 2 };\nconst d: Record<string, number> = { ...left };`,
    rest: `const whole: Record<string, number> = { z: 0, a: 1, b: 2 };\nconst { z, ...d } = whole;`, reduced: `const d = ["a", "b"].reduce<Record<string, number>>((all, k, n) => ({ ...all, [k]: n + 1 }), {});`, computed: `const key = ns.length > 1 ? "a" : "z";\nconst d: Record<string, number> = { [key]: 1, [\`\${"b"}\`]: 2 };`, evolved: `let d;\nd = { a: 1, b: 2 } as Record<string, number>;`, parsed: `const d = JSON.parse("{\\"a\\":1,\\"b\\":2}") as Record<string, number>;`,
  };
  const uses = {
    keys: `result.emit(Object.keys(d).sort().join());`, order: `result.emit(Object.keys(d).join());`, sum: `result.emit(Object.values(d).reduce<number>((a, x) => a + (x ?? 0), 0));`, entries: `for (const [k, x] of Object.entries(d)) result.emit(\`\${k}\${x}\`);`, forIn: `const seen: string[] = [];\nfor (const k in d) seen.push(k);\nresult.emit(seen.join());`, sorted: `result.emit(Object.entries(d).sort(([, x], [, y]) => (y ?? 0) - (x ?? 0)).map(([k]) => k).join());`,
    read: `result.emit([d["a"] ?? -1, d.a ?? -1]);`, has: `result.emit(["a" in d, Object.hasOwn(d, "b"), "x" in d]);`, rest: `const { a, ...others } = d;\nresult.emit([a ?? -1, Object.keys(others).join()]);`, spreadOver: `const e = { ...d, a: 9 };\nresult.emit([e["a"] ?? -1, Object.keys(e).length]);`, spreadInto: `const e: Record<string, number | string | undefined> = { x: "first", ...d };\nresult.emit(Object.keys(e).join());`, map: `const m = new Map(Object.entries(d));\nresult.emit([m.size, m.get("a") ?? -1]);`, mapped: `const e = Object.fromEntries(Object.entries(d).map(([k, x]) => [k.toUpperCase(), (x ?? 0) * 2]));\nresult.emit(e);`, emitted: `result.emit({ ...d });`, whole: `result.emit(d);`, json: `result.emit(JSON.stringify(d));`,
    parameter: `const total = (x: Readonly<Record<string, number | undefined>>): number => Object.values(x).reduce<number>((a, n) => a + (n ?? 0), 0);\nresult.emit(total(d));`, generic: `const size = <X extends object>(x: X): number => Object.keys(x).length;\nresult.emit(size(d));`,
  };
  const writes = { set: `d["a"] = 7;\nresult.emit(d["a"] ?? -1);`, count: `for (const k of ["a", "a"] as const) d[k] = (d[k] ?? 0) + 1;\nresult.emit(d["a"] ?? -1);`, add: `const k = "a" as const;\nd[k] ??= 5;\nresult.emit(d[k] ?? -1);`, aliased: `const e = d;\ne["b"] = 8;\nresult.emit(d["b"] ?? -1);`, copied: `const e = { ...d };\ne["b"] = 8;\nresult.emit([d["b"] ?? -1, e["b"] ?? -1]);` };
  const removes = { deleted: `delete d["a"];\nresult.emit(["a" in d, Object.keys(d).join()]);`, deletedInLoop: `for (const k of Object.keys(d)) if (k === "b") delete d[k];\nresult.emit(Object.keys(d).join());`, deletedForIn: `for (const k in d) if (k === "a") delete d[k];\nresult.emit(Object.keys(d).join());` };
  let i = 0;
  for (const [sn, s] of Object.entries(sources)) for (const [un, u] of [...Object.entries(uses), ...(sn === "readonly" ? [] : Object.entries(writes)), ...(["readonly", "named", "keyed", "enumerated", "optionalNamed", "partial"].includes(sn) ? [] : Object.entries(removes))]) {
    // An enum stands at the top of the file.
    const at = /^enum .*\n/.exec(s)?.[0] ?? "";
    for (const where of [CONTEXTS[i++ % CONTEXTS.length], CONTEXTS[(i * 3) % CONTEXTS.length]]) await set.addOrSkip(`dictionary:${sn}|${un}|${where}`, `${NS}${at}${contexts[where](`${s.slice(at.length)}\n${u}`)}\n`);
  }
}

// ---- a function from one form, used by another ---------------------------------------------------------------------

async function functions(set) {
  const sources = {
    plain: `const f = (x: number): number => x + 1;`, byDefault: `function f(x: number, by = 10): number { return x + by; }`, optional: `const f = (x: number, by?: number): number => x + (by ?? 10);`, restful: `const f = (x: number, ...more: number[]): number => x + more.length * 10;`, overloaded: `function f(x: number): number;\nfunction f(x: number, by: number): number;\nfunction f(x: number, by?: number): number { return x + (by ?? 10); }`, generic: `const f = <X,>(x: X): X => x;`,
    patterned: `const f = (x: number, { by = 10 }: { by?: number } = {}): number => x + by;`, nullable: `const f = (x: number | null): number => (x ?? 0) + 1;`, narrow: `const f = (x: number): 1 | 2 => x > 1 ? 2 : 1;`, closure: `let n = 0;\nconst f = (x: number): number => { n += x; return n; };`, made: `const make = (by: number) => (x: number): number => x * by;\nconst f = make(3);`, method: `const holder = { by: 3, f(x: number): number { return x * 3; } };\nconst f = (x: number): number => holder.f(x);`, chosen: `const f = ns.length > 1 ? (x: number): number => x + 1 : (x: number): number => x - 1;`, evolved: `let f;\nif (ns.length > 1) f = (x: number): number => x + 1; else f = (x: number): number => x - 1;`, fromGetter: `const holder = { get f(): (x: number) => number { return x => x + 5; } };\nconst f = holder.f;`, fromList: `const f = [(x: number): number => x + 1][0];`, fromMap: `const f = new Map([["a", (x: number): number => x + 1]]).get("a")!;`,
  };
  const uses = {
    called: `result.emit(f(3));`, mapped: `result.emit(ns.map(x => f(x)).join());`, element: `const fs = [f, (x: number): number => x * 100];\nresult.emit(fs.map(g => g(2)).join());`, typedElement: `const fs: ((x: number) => number)[] = [(x: number): number => x * 100, f];\nresult.emit(fs.map(g => g(2)).join());`, pushed: `const fs: ((x: number) => number)[] = [];\nfs.push(f);\nresult.emit(fs[0](2));`, record: `const table: Record<string, (x: number) => number> = { f, twice: x => x * 2 };\nresult.emit([table["f"](2), table["twice"](2)]);`, map: `const table = new Map<string, (x: number) => number>([["f", f]]);\nresult.emit(table.get("f")?.(2) ?? -1);`, member: `const o: { readonly g: (x: number) => number } = { g: f };\nresult.emit(o.g(2));`, optionalMember: `const o: { g?: (x: number) => number } = { g: f };\nresult.emit(o.g?.(2) ?? -1);`,
    argument: `const twice = (g: (x: number) => number): number => g(g(1));\nresult.emit(twice(f));`, typed: `const g: (x: number) => number = f;\nresult.emit(g(2));`, constant: `const g = f;\nresult.emit(g(2));`, evolved: `let g;\nif (ns.length > 1) g = f; else g = null;\nconst h = g;\nresult.emit(h === null ? "none" : h(2));`, conditional: `const g = ns.length > 1 ? f : (x: number): number => -x;\nresult.emit(g(2));`, nullish: `const none = undefined as ((x: number) => number) | undefined;\nconst g = none ?? f;\nresult.emit(g(2));`, genericApply: `const apply = <A, B>(g: (a: A) => B, a: A): B => g(a);\nresult.emit(apply(f, 2));`, composed: `const compose = <A, B, C>(g: (a: A) => B, h: (b: B) => C) => (a: A): C => h(g(a));\nresult.emit(compose((s: string): number => s.length, f)("abc"));`, interfaced: `interface Step { run(x: number): number }\nconst step: Step = { run: f };\nresult.emit(step.run(2));`, returned: `const give = (): ((x: number) => number) => f;\nresult.emit(give()(2));`, awaited: `const later = async (g: (x: number) => number | Promise<number>): Promise<number> => await g(2);\nresult.emit(await later(f));`, voided: `const each = (g: (x: number) => void): void => { ns.forEach(x => g(x)); };\neach(f);\nresult.emit(typeof f);`, reduced: `result.emit(ns.reduce((a, x) => a + f(x), 0));`, spreadArguments: `const passed: [number] = [2];\nresult.emit(f(...passed));`,
  };
  const passed = { mapPassed: `result.emit(ns.map(f).join());`, filterPassed: `result.emit(ns.filter((x, i) => f(x) > i).length);`, fromPassed: `result.emit(Array.from(ns, f).join());`, flatPassed: `result.emit(ns.flatMap(x => [f(x), x]).join());` };
  let i = 0;
  for (const [sn, s] of Object.entries(sources)) for (const [un, u] of [...Object.entries(uses), ...Object.entries(passed).filter(([p]) => !["patterned", "restful"].includes(sn) || !/^(map|from)/.test(p))]) {
    const ways = /\bawait\b/.test(u) ? ["top", "async"] : CONTEXTS;
    for (const where of [ways[i++ % ways.length], ways[(i * 3) % ways.length]]) await set.addOrSkip(`function:${sn}|${un}|${where}`, `${NS}${contexts[where](`${s}\n${u}`)}\n`);
  }
}

// ---- a key held in a variable --------------------------------------------------------------------------------------

async function keys(set) {
  const sources = {
    chosen: `const k = ns.length > 1 ? "b" : "a";`, typed: `type K = "a" | "b";\nconst k = (["a", "b"] as K[])[1];`, keyof: `const whole = { a: 1, b: 2 };\nconst k: keyof typeof whole = "b" as keyof typeof whole;`, looped: `let k: "a" | "b" = "a";\nfor (const x of ["a", "b"] as const) k = x;`, called: `const pick = (n: number): "a" | "b" => n > 1 ? "b" : "a";\nconst k = pick(ns.length);`, matched: `const found = /[ab]$/.exec("xb")?.[0];\nconst k = found === "b" ? "b" : "a";`, evolved: `let k;\nif (ns.length > 1) k = "b" as const; else k = "a" as const;`, enumerated: `enum K { A = "a", B = "b" }\nconst k = [K.A, K.B][1];`, member: `const from = { k: "b" as "a" | "b" };\nconst { k } = from;`,
  };
  const uses = {
    read: `const o = { a: 1, b: 2 };\nresult.emit(o[k]);`, mixed: `const o = { a: 1, b: "t" };\nresult.emit(o[k]);`, write: `const o = { a: 1, b: 2 };\no[k] = 5;\no[k]++;\nresult.emit([o.a, o.b]);`, optional: `const o: { a?: number; b?: number } = { a: 1 };\nresult.emit(o[k] ?? "none");`, dictionary: `const d: Record<string, number> = {};\nd[k] = (d[k] ?? 0) + 1;\nresult.emit([Object.keys(d).join(), d[k]]);`, literal: `const d: Record<string, number> = { [k]: 3, x: 1 };\nresult.emit(Object.keys(d).join());`, record: `const d: Record<"a" | "b", number[]> = { a: [], b: [] };\nd[k].push(4);\nresult.emit([d.a.length, d.b.length]);`, table: `const d = { a: (x: number): number => x, b: (x: number): number => x * 2 };\nresult.emit(d[k](4));`, switched: `switch (k) { case "a": result.emit(1); break; case "b": result.emit(2); break; }`, map: `const m = new Map<string, number>([[k, 1]]);\nresult.emit([m.get("b") ?? -1, m.has("a")]);`, text: `result.emit([k + "!", \`<\${k}>\`, k.length, k === "b"]);`, listed: `result.emit([["a", "b"].includes(k), ["a", "b"].indexOf(k)]);`, generic: `const get = <X, Y extends keyof X>(x: X, y: Y): X[Y] => x[y];\nresult.emit(get({ a: 1, b: 2 }, k));`, getter: `const o = { a: 1, get b(): number { return 2; } };\nresult.emit(o[k]);`,
  };
  for (const [sn, s] of Object.entries(sources)) for (const [un, u] of Object.entries(uses)) for (const where of CONTEXTS.filter((_, n) => (n + sn.length + un.length) % 4 === 0)) {
    const at = /^enum .*\n/.exec(s)?.[0] ?? "", asText = sn === "enumerated" && /"b"\)|=== "b"|case|includes|\[k\]: 3/.test(u);
    if (asText) continue;
    await set.addOrSkip(`key:${sn}|${un}|${where}`, `${NS}${at}${contexts[where](`${s.slice(at.length)}\n${u}`)}\n`);
  }
}

// ---- single forms that Caldril came to take later, as a program would use them --------------------------------

async function news(set) {
  const forms = {
    lookahead: `result.emit("VM-LOAD-001,VM-2".split(/,(?=VM)/));\nresult.emit([..."a1b22c".matchAll(/\\d+(?=c)/g)].map(m => m[0]).join());`, lookbehind: `result.emit("cost: 42 and 7".match(/(?<=cost: )\\d+/)?.[0] ?? "none");\nresult.emit("a-b_c".replace(/(?<!-)[bc]/g, "X"));`, unicode: `result.emit("Émile's naïve 3 plans".match(/\\p{L}+/gu)?.join("|") ?? "none");\nresult.emit("a1-b2".replace(/\\P{L}/gu, ""));`, thousands: `result.emit("1234567".replace(/\\B(?=(\\d{3})+(?!\\d))/g, ","));`, namedLook: `const m = /(?<key>[A-Z]+)-(?<n>\\d+)(?!\\d)/.exec("see VM-12.");\nresult.emit(m === null ? "none" : [m.groups?.["key"] ?? "", m.groups?.["n"] ?? "", m.index]);`, camel: `result.emit("parseHTTPRequest".split(/(?<=[a-z])(?=[A-Z])/).join("_").toLowerCase());`,
    oldest: `const cache = new Map([["a", 1], ["b", 2]]);\nconst oldest = cache.keys().next().value;\nif (oldest !== undefined) cache.delete(oldest);\nresult.emit([...cache.keys()].join());`, keptIterator: `const it = [1, 2, 3][Symbol.iterator]();\nresult.emit(it.next().value ?? -1);\nresult.emit([...it].join());`, keptEntries: `const it = new Map([["a", 1], ["b", 2]]).entries();\nconst first = it.next();\nresult.emit(first.done ? "none" : first.value[0]);\nfor (const [k, n] of it) result.emit(k + String(n));`, stepped: `const it = new Set(["x", "y"]).values();\nfor (let s = it.next(); !s.done; s = it.next()) result.emit(s.value);`, zipped: `const a = [1, 2, 3].values(), b = ["x", "y"].values();\nfor (;;) { const p = a.next(), q = b.next(); if (p.done || q.done) break; result.emit(q.value + String(p.value)); }`, live: `const l = [1, 2];\nconst it = l.values();\nit.next();\nl.push(3);\nresult.emit([...it].join());`,
    maybePromise: `const load = (x: string | Promise<string>): Promise<number> => (async () => (await x).length)();\nresult.emit([await load("abc"), await load(Promise.resolve("ab"))]);`, maybeHandler: `interface Plugin { name: string; onLoad?: () => Promise<number> | number }\nconst plugins: Plugin[] = [{ name: "a" }, { name: "b", onLoad: async () => 2 }, { name: "c", onLoad: () => 3 }];\nfor (const p of plugins) result.emit([p.name, (await p.onLoad?.()) ?? -1]);`, superAfter: `class Shape { constructor(readonly name: string) {} }\nclass Box extends Shape { constructor(w: number, h: number) { if (w < 0) throw new RangeError("w"); const label = \`\${w}x\${h}\`; super(label); } }\nresult.emit(new Box(2, 3).name);\ntry { new Box(-1, 1); } catch (e) { result.emit(e instanceof RangeError ? e.message : "other"); }`, superDefaults: `class Failure extends Error { readonly code: number; constructor(code: number, text?: string) { const full = text ?? \`code \${code}\`; super(full); this.code = code; } }\nconst f = new Failure(4);\nresult.emit([f.message, f.code, f instanceof Failure]);`,
    lazy: `let made = 0;\nconst lazy = { store: null as number[] | null, get rows(): number[] { return this.store ??= [++made]; } };\nresult.emit([lazy.rows.length, lazy.rows[0], made]);`, clamped: `const box = { low: 0, value: 5, get shown(): number { return this.value; }, set shown(x: number) { this.value = Math.max(this.low, x); } };\nbox.shown = -4;\nbox.shown += 2;\nresult.emit([box.shown, box.value]);`, viewed: `interface View { readonly count: number; readonly label: string }\nconst view = (xs: readonly number[]): View => ({ get count() { return xs.length; }, get label() { return \`\${xs.length} rows\`; } });\nconst rows = [1];\nconst v = view(rows);\nrows.push(2);\nresult.emit([v.count, v.label]);`, getterRest: `const o = { get a(): number { return 1; }, b: 2, c: 3 };\nconst { a, ...others } = o;\nresult.emit([a, Object.values(others).join()]);`, getterSpread: `let n = 0;\nconst o = { get next(): number { return ++n; } };\nconst p = { ...o };\nresult.emit([p.next, p.next, o.next]);`,
    omit: `interface Row { id: number; kind: string; title: string | null }\nconst rows: Row[] = [{ id: 1, kind: "a", title: null }, { id: 2, kind: "b", title: "t" }];\nresult.emit(rows.map(({ kind, ...others }) => others).map(r => \`\${r.id}\${r.title}\`).join());`, omitKey: `const omit = (d: Record<string, number>, k: string): Record<string, number> => { const { [k]: gone, ...others } = d; return others; };\nresult.emit(omit({ a: 1, b: 2 }, "a"));`, props: `const tag = ({ name, children = [], ...attributes }: { name: string; children?: string[]; id?: string; title?: string }): string => \`<\${name}\${Object.entries(attributes).map(([k, v]) => \` \${k}="\${v}"\`).join("")}>\${children.join("")}</\${name}>\`;\nresult.emit([tag({ name: "p", id: "x" }), tag({ name: "b", children: ["y"], title: "t" })]);`, merge: `interface Options { limit: number; prefix: string; deep?: boolean }\nconst DEFAULTS: Options = { limit: 9, prefix: "" };\nconst run = (given: Partial<Options> = {}): string => { const { limit, ...others } = { ...DEFAULTS, ...given }; return \`\${limit}|\${others.prefix}|\${others.deep ?? "-"}\`; };\nresult.emit([run(), run({ limit: 1, deep: true }), run({ prefix: "VM" })]);`, equalKeys: `const same = (x: Record<string, number>, y: Record<string, number>): boolean => { const k = Object.keys(x); return k.length === Object.keys(y).length && k.every(n => x[n] === y[n]); };\nresult.emit([same({ a: 1 }, { a: 1 }), same({ a: 1 }, { a: 2 }), same({ a: 1 }, { a: 1, b: 2 })]);`, diff: `interface Row { id: number; name: string; done: boolean }\nconst was: Row = { id: 1, name: "a", done: false }, now: Row = { ...was, name: "b" };\nconst changed: string[] = [];\nfor (const k in now) if (now[k as keyof Row] !== was[k as keyof Row]) changed.push(k);\nresult.emit(changed);`, typedKeys: `const keysOf = <X extends object>(x: X): (keyof X)[] => Object.keys(x) as (keyof X)[];\nconst o = { a: 1, b: 2 };\nresult.emit(keysOf(o).reduce((n, k) => n + o[k], 0));`,
    dispatch: `const handlers = { add: (x: number, by = 1): number => x + by, twice: (x: number): number => x * 2 };\ntype Name = keyof typeof handlers;\nconst run = (n: Name, x: number): number => handlers[n](x);\nresult.emit([run("add", 3), run("twice", 3)]);`, steps: `const steps: ((x: number) => number)[] = [x => x + 1, Math.abs, (x, by = 2) => x * by];\nresult.emit(steps.reduce((x, f) => f(x), -4));`, numbers: `result.emit(["1", "2", "x"].map(Number).filter(n => !Number.isNaN(n)).join());\nresult.emit(["a", "", "b"].filter(Boolean).join());`, parseInts: `result.emit(["10", "10", "10"].map(s => parseInt(s)).join());`, sorters: `const by = { name: (a: { name: string }, b: { name: string }): number => a.name < b.name ? -1 : 1, size: (a: { size: number }, b: { size: number }): number => b.size - a.size };\nconst rows = [{ name: "b", size: 1 }, { name: "a", size: 2 }, { name: "c", size: 3 }];\nresult.emit([[...rows].sort(by.name).map(r => r.name).join(""), [...rows].sort(by.size).map(r => r.name).join("")]);`,
    bestSoFar: `let best;\nfor (const r of [{ n: 1, id: "a" }, { n: 5, id: "b" }, { n: 2, id: "c" }]) if (best === undefined || r.n > best.n) best = r;\nresult.emit(best?.id ?? "none");`, stateMachine: `let state;\nstate = { at: "start" as const };\nconst seen: string[] = [state.at];\nif (ns.length > 1) state = { at: "end" as const, code: 3 };\nseen.push(state.at);\nresult.emit(seen);\nresult.emit("code" in state ? state.code : -1);`, textOrList: `let out;\nif (ns.length > 1) out = ns.map(n => String(n)); else out = "none";\nconst shown = typeof out === "string" ? out : out.join("+");\nresult.emit(shown);`, attempt: `let got;\ntry { got = JSON.parse("{") as JsonValue; } catch (e) { got = e instanceof Error ? e.name : null; }\nconst w = got;\nresult.emit(typeof w === "string" ? w : "parsed");`, message: `let message;\nconst n = ns.length;\nif (n === 0) message = null; else if (n === 1) message = "one"; else message = { count: n };\nconst m = message;\nresult.emit(m === null ? "none" : typeof m === "string" ? m : m.count);`,
    enumKeys: `enum Level { Low = 1, High }\nconst names: Record<Level, string> = { [Level.Low]: "low", [Level.High]: "high" };\nconst of = (n: number): Level => n > 1 ? Level.High : Level.Low;\nresult.emit(ns.map(n => names[of(n)]).join());`, enumSwitch: `enum Kind { Rule = "rule", Test = "test" }\nconst size = (k: Kind): number => { switch (k) { case Kind.Rule: return 1; case Kind.Test: return 2; } };\nresult.emit([Kind.Rule, Kind.Test].map(size).join());`, headers: `interface Headers { [name: string]: string | undefined; accept?: string }\nconst h: Headers = { accept: "json", "x-id": "7" };\nresult.emit([h.accept ?? "-", h["x-id"] ?? "-", h["none"] ?? "-", Object.keys(h).join()]);`, dataKeys: `const d: { [k: \`data-\${string}\`]: number } = { "data-a": 1 };\nd["data-b"] = 2;\nresult.emit(Object.values(d).join());`, bigText: `const big = 12345678901234567890n;\nresult.emit([String(big % 97n), typeof big, big > 5]);`,
  };
  for (const [n, body] of Object.entries(forms)) for (const where of CONTEXTS) {
    if (/\bawait /.test(body.replace(/async \(\) => \(await x\)/, "")) && where !== "top" && where !== "async") continue;
    if (/^enum /.test(body)) { const end = body.indexOf("\n") + 1; await set.addOrSkip(`new:${n}|${where}`, `${NS}${body.slice(0, end)}${contexts[where](body.slice(end))}\n`); }
    else await set.addOrSkip(`new:${n}|${where}`, `${NS}${contexts[where](body)}\n`);
  }
}

/**
 * Pieces that Caldril refused in whatever they met when the set was made, by a program's id: the forms are newer, or not Caldril's. They are the
 * set joins-next, so that a refusal in joins says something about the compiler. Move a line out when the compiler takes it.
 */
const LATER = [
  /^let:(members|shared|tagged|nested|nullable|functions|tuples)\|(branches|overwritten|switched|looped|loopedBoth|caught|conditional|twice)\|/, /^let:collections\|/, /^let:[^|]*\|[^|]*\|yielded\|/, /^list:[^|]*\|assigned\|/, /^list:(collections|functions)\|/,
  /^(let|list):(members\|.*\|(keys|spread)|tagged\|.*\|(values|spread)|nested\|.*\|spread|listText\|.*\|at|lists\|.*\|join|tuples\|.*\|join)\|/, /^change:[^|]*\|setter\|/, /^guard:[^|]*\|[^|]*\|generic(Loop|First|Split)\|/, /^shared:(getterThen|dictionaryThen)\|/,
  /^fallback:(at|found|popped|got|optional|nested|variable|nullable|called|parameter|itemMember)\|[^|]*\|(empty|partial)\|/, /^fallback:[^|]*\|[^|]*\|[^|]*\|(partial|optionalType|argument)\|/,
  /^object:(getter|accessors|thisGetter|derived|spreadGetter|evolved|fromList)\|/, /^object:[^|]*\|(keys|values|entries|entriesObject|forIn|rest|restRename|spreadOver|dictionary|dictionaryValues|json|parameter|keyed|removed)\|/,
  /^dictionary:(optionalNamed|spread|spreadRecord|spreadInstance|spreadRest|rest|reduced|evolved|parsed)\|/, /^dictionary:[^|]*\|(forIn|has|rest|spreadOver|spreadInto|emitted|parameter|generic|deleted|deletedForIn)\|/, /^function:(evolved|fromGetter)\|/, /^function:[^|]*\|(evolved|awaited)\|/, /^key:[^|]*\|(generic|getter)\|/,
  /^new:(lookahead|lookbehind|unicode|thousands|namedLook|camel|oldest|keptIterator|keptEntries|stepped|zipped|live|maybeHandler|superAfter|superDefaults|lazy|clamped|viewed|getterRest|getterSpread|omitKey|props|diff|typedKeys|dispatch|steps|bestSoFar|stateMachine|attempt|message|headers|dataKeys)\|/,
];
async function all() {
  const set = new Programs();
  for (const family of [variables, lists, changes, guards, fallbacks, objects, dictionaries, functions, keys, news]) await family(set);
  if (set.skipped > 0) console.log(`${set.skipped} left out: they fail on Node`);
  return set.list;
}
/** The set without those pieces, and the set of them. */
export const joins = async () => (await all()).filter(p => !LATER.some(l => l.test(p.id)));
export const joinsNext = async () => (await all()).filter(p => LATER.some(l => l.test(p.id)));
