// A value that is made at another type than its own, then asked what it has: a step of a chain, a result, an error or a tuple whose
// literal has other members, or another length, on each branch. The programs follow what is usually written over rows of data.
import { contexts, Programs } from "./node.mjs";

const CONTEXTS = Object.keys(contexts);
const NS = `const ns: number[] = [1, 2];\n`;

// ---- chains of map, filter, sort, reduce, flatMap and entries -----------------------------------------------------

/** Where a chain begins: its declaration, the list, and a step's parameter with what it calls id, kind and n (4, 0 and 7). */
const starts = {
  rows: [`const rows = [{ id: 1, kind: "a", n: 4 }, { id: 2, kind: "b", n: 0 }, { id: 3, kind: "a", n: 7 }];`, "rows", "r", { id: "r.id", kind: "r.kind", n: "r.n" }],
  typedRows: [`const rows: readonly Row[] = [{ id: 1, kind: "a", n: 4 }, { id: 2, kind: "b", n: 0 }, { id: 3, kind: "a", n: 7 }];`, "rows", "({ id, kind, n })", { id: "id", kind: "kind", n: "n" }],
  entries: [`const by: Record<string, number> = { a: 4, b: 0, c: 7 };`, "Object.entries(by)", "([kind, n], i)", { id: "i + 1", kind: "kind", n: "n" }],
  mapEntries: [`const by = new Map([["a", 4], ["b", 0], ["c", 7]]);`, "[...by]", "([kind, n], i)", { id: "i + 1", kind: "kind", n: "n" }],
  numbers: [`const xs = [4, 0, 7];`, "xs", "(n, i)", { id: "i + 1", kind: "String(n)", n: "n" }],
  texts: [`const text = "a=4;b=0;c=7";`, `text.split(";")`, "(s, i)", { id: "i + 1", kind: `(s.split("=")[0] ?? "")`, n: `Number(s.split("=")[1] ?? "0")` }],
};
/** The step whose literal differs by branch, and what may be asked of its result x. */
const steps = {
  lacking: [v => `${v.n} > 0 ? { id: ${v.id}, n: ${v.n} } : { id: ${v.id} }`, "map", { in: `"n" in x`, value: "x.n ?? -1", absent: "x.n === undefined", arm: `"n" in x ? x.n : "none"`, id: "x.id" }],
  either: [v => `${v.n} > 0 ? { id: ${v.id}, n: ${v.n} } : { id: ${v.id}, why: ${v.kind} }`, "map", { in: `"why" in x`, value: "x.why ?? x.n ?? -1", arm: `"why" in x ? x.why : x.n`, absent: "[x.n === undefined, x.why === undefined].join()" }],
  returned: [v => `{ if (${v.n} === 0) return { id: ${v.id}, why: "zero" }; return { id: ${v.id}, n: ${v.n} }; }`, "map", { in: `"n" in x`, value: `x.why ?? "ok"`, arm: `"n" in x ? x.n : x.why`, id: "x.id" }],
  tagged: [v => `${v.n} > 0 ? { id: ${v.id}, k: "n" as const, n: ${v.n} } : { id: ${v.id}, k: "s" as const, s: ${v.kind} }`, "map", { tag: "x.k", arm: `x.k === "n" ? x.n : x.s`, in: `"s" in x`, not: `x.k !== "s" && x.n > 5` }],
  flagged: [v => `${v.n} > 0 ? { id: ${v.id}, ok: true as const, n: ${v.n} } : { id: ${v.id}, ok: false as const, error: ${v.kind} }`, "map", { flag: "x.ok", arm: "x.ok ? x.n : x.error", in: `"error" in x` }],
  nullMember: [v => `({ id: ${v.id}, v: ${v.n} > 0 ? ${v.n} : null })`, "map", { value: "x.v ?? -1", isNull: "x.v === null", typeof: "typeof x.v", text: "`${x.v}`" }],
  mixedMember: [v => `({ id: ${v.id}, v: ${v.n} > 0 ? ${v.n} : ${v.kind} })`, "map", { typeof: "typeof x.v", arm: `typeof x.v === "number" ? x.v + 1 : x.v.length`, text: "`${x.v}`" }],
  undefinedMember: [v => `({ id: ${v.id}, v: ${v.n} > 0 ? ${v.n} : undefined })`, "map", { value: "x.v ?? -1", in: `"v" in x`, absent: "x.v === undefined" }],
  innerLiteral: [v => `${v.n} > 0 ? { id: ${v.id}, i: { n: ${v.n} } } : { id: ${v.id}, i: { s: ${v.kind} } }`, "map", { in: `"n" in x.i`, arm: `"n" in x.i ? x.i.n : x.i.s` }],
  innerNull: [v => `({ id: ${v.id}, i: ${v.n} > 0 ? { n: ${v.n} } : null })`, "map", { value: "x.i?.n ?? -1", isNull: "x.i === null" }],
  spreadMaybe: [v => `({ id: ${v.id}, ...(${v.n} > 0 ? { n: ${v.n} } : {}) })`, "map", { in: `"n" in x`, value: "x.n ?? -1" }],
  listed: [v => `${v.n} > 0 ? [{ id: ${v.id}, n: ${v.n} }, { id: ${v.id} }] : [{ id: ${v.id} }]`, "flatMap", { in: `"n" in x`, id: "x.id" }],
  dropped: [v => `${v.n} > 0 ? [{ id: ${v.id}, n: ${v.n} }] : []`, "flatMap", { value: "x.n", in: `"n" in x`, id: "x.id" }],
  orNull: [v => `${v.n} > 0 ? { id: ${v.id}, n: ${v.n} } : null`, "map", { value: "x?.n ?? -1", isNull: "x === null", truthy: "x ? x.id : 0" }],
  scalar: [v => `${v.n} > 0 ? ${v.n} : ${v.kind}`, "map", { typeof: "typeof x", arm: `typeof x === "number" ? x + 1 : x.length`, text: "`${x}`" }],
  threeWay: [v => `${v.n} > 5 ? { id: ${v.id}, big: true } : ${v.n} > 0 ? { id: ${v.id}, n: ${v.n} } : { id: ${v.id}, why: ${v.kind} }`, "map", { in: `["big", "n", "why"].length > 0 && "big" in x`, arm: `"big" in x ? "big" : "why" in x ? x.why : x.n`, value: "x.big ?? x.n ?? x.why" }],
  declared: [v => `${v.n} > 0 ? { id: ${v.id}, n: ${v.n} } : { id: ${v.id} }`, "typed", { in: `"n" in x`, value: "x.n ?? -1", absent: "x.n === undefined" }],
};
/** What stands between the step and the question; each keeps the element. nullable: whether an element may be null or a scalar. */
const middles = {
  none: "", kept: ".filter(x => x !== null)", indexed: ".filter((_, i) => i > 0)", sliced: ".slice(0, 2)", reversed: ".toReversed()", same: ".map(x => x)", boxed: ".map(x => ({ x })).map(({ x }) => x)", paired: ".map((x, i) => [i, x] as const).map(([, x]) => x)", doubled: ".flatMap(x => [x, x])", spliced: ".with(0, LIST[1])", joined: ".concat(LIST.slice(0, 1))",
  sorted: ".sort((a, b) => (a?.id ?? 0) - (b?.id ?? 0)).reverse()", sortedCopy: ".toSorted(() => 0)", byName: null, byMap: null, bySet: null, copied: null, grouped: null,
};
const wholes = { byName: l => `Object.values(Object.fromEntries(${l}.map((x, i) => [\`k\${i}\`, x])))`, byMap: l => `[...new Map(${l}.map((x, i) => [i, x])).values()]`, bySet: l => `[...new Set(${l})]`, copied: l => `[...${l}]`, grouped: l => `[...${l}.reduce((m, x, i) => m.set(i % 2, x), new Map<number, (typeof LIST)[number]>()).values()]` };
const ends = {
  mapped: (l, q) => `result.emit(${l}.map(x => String(${q})).join());`, looped: (l, q) => `for (const x of ${l}) result.emit(String(${q}));`, first: (l, q) => `const [x] = ${l};\nresult.emit(String(${q}));`, last: (l, q) => `const x = ${l}.at(-1)!;\nresult.emit(String(${q}));`, read: (l, q) => `const done = ${l};\nfor (let i = 0; i < done.length; i++) { const x = done[i]; result.emit(String(${q})); }`,
  folded: (l, q) => `result.emit(${l}.reduce((s, x) => s + "/" + String(${q}), ""));`, forEach: (l, q) => `${l}.forEach(x => { result.emit(String(${q})); });`, entries: (l, q) => `for (const [i, x] of ${l}.entries()) result.emit(\`\${i}:\${${q}}\`);`, counted: (l, q) => `const n = new Map<string, number>();\nfor (const x of ${l}) { const k = String(${q}); n.set(k, (n.get(k) ?? 0) + 1); }\nresult.emit([...n].map(([k, c]) => k + c).join());`,
};
async function chains(set) {
  const S = Object.keys(starts), E = Object.keys(ends); let i = 0;
  const add = async (sn, tn, mids, en, qn) => {
    if (tn === "orNull" && en === "last") en = "first"; // a ! would deny the null.
    const [make, list, param, v] = starts[sn], [body, how, asks] = steps[tn], where = CONTEXTS[i++ % CONTEXTS.length];
    const p = param.startsWith("(") ? param : `${param}`, step = how === "typed" ? `.map((${param.startsWith("(") ? param.slice(1, -1) : param}): Out => (${body(v)}))` : `.${how}(${p} => ${body(v)})`;
    const lines = [make, `const made = ${list}${step};`]; let at = "made";
    mids.forEach((m, n) => { const next = `mid${n}`; lines.push(`const ${next} = ${wholes[m] ? wholes[m](at).replaceAll("LIST", at) : at + middles[m].replaceAll("LIST", at)};`); at = next; });
    // Every second one as a single expression, as it is often written, where no step names its list.
    let text = `${lines.join("\n")}\n${ends[en](at, asks[qn])}`;
    if (i % 2 === 0 && mids.every(m => !/LIST/.test(middles[m] ?? "LIST"))) text = `${make}\n${ends[en](`${list}${step}${mids.map(m => middles[m]).join("")}`, asks[qn])}`;
    await set.addOrSkip(`chain:${sn}|${tn}|${mids.join("+") || "none"}|${en}|${qn}|${where}`, `${NS}${sn === "typedRows" ? "interface Row { readonly id: number; readonly kind: string; readonly n: number }\n" : ""}${how === "typed" ? "type Out = { id: number; n?: number };\n" : ""}${contexts[where](text)}\n`);
  };
  const M = Object.keys(middles);
  for (const tn of Object.keys(steps)) {
    const Q = Object.keys(steps[tn][2]), usable = M.filter(m => !(m === "sorted" && tn === "scalar") && !(m === "kept" && tn !== "orNull"));
    for (const sn of S) for (const qn of Q) await add(sn, tn, [], E[i % E.length], qn);
    for (const m of usable) for (const qn of Q) await add(S[i % S.length], tn, m === "none" ? [] : [m], E[(i * 5) % E.length], qn);
    for (const en of E) for (const qn of Q) await add(S[(i * 5) % S.length], tn, [], en, qn);
    // Two steps between, each pair once over all makers.
    for (const [a, m] of usable.slice(1).entries()) for (const [b, k] of usable.slice(1).entries()) if ((a * 3 + b + Object.keys(steps).indexOf(tn)) % 9 === 0) await add(S[i % S.length], tn, [m, k], E[(i * 7) % E.length], Q[i % Q.length]);
  }
  // Folds that make their value: the start is a literal, and each turn another.
  const folds = {
    record: ["ROWS.reduce((a, r) => r.n > 0 ? { ...a, [r.kind]: r.n } : a, {} as Record<string, number>)", x => [`Object.keys(${x}).join()`, `${x}["a"] ?? -1`, `${x}["b"] ?? -1`]], best: ["ROWS.reduce((a, b) => b.n > a.n ? b : a)", x => [`${x}.id`, `${x}.kind`]], sums: ["ROWS.reduce((a, r) => ({ sum: a.sum + r.n, last: r.n > 0 ? r.kind : a.last }), { sum: 0, last: \"-\" })", x => [`${x}.sum`, `${x}.last`]], nullStart: ["ROWS.reduce<{ id: number; n: number } | null>((a, r) => a === null || r.n > a.n ? { id: r.id, n: r.n } : a, null)", x => [`${x}?.id ?? -1`, `${x} === null`]],
    optionalGrown: ["ROWS.reduce<{ sum: number; low?: string }>((a, r) => r.n > 0 ? { ...a, sum: a.sum + r.n } : { ...a, low: r.kind }, { sum: 0 })", x => [`${x}.sum`, `${x}.low ?? "-"`, `"low" in ${x}`]], optionalNever: ["ROWS.reduce<{ sum: number; high?: string }>((a, r) => r.n > 90 ? { sum: a.sum, high: r.kind } : { sum: a.sum + r.n }, { sum: 0 })", x => [`${x}.sum`, `${x}.high ?? "-"`, `"high" in ${x}`]], lists: ["ROWS.reduce<{ yes: number[]; no: string[] }>((a, r) => { if (r.n > 0) a.yes.push(r.n); else a.no.push(r.kind); return a; }, { yes: [], no: [] })", x => [`${x}.yes.join()`, `${x}.no.join()`]], groups: ["ROWS.reduce((m, r) => m.set(r.kind, [...(m.get(r.kind) ?? []), r.n > 0 ? { n: r.n } : { why: \"zero\" }]), new Map<string, ({ n: number } | { why: string })[]>())", x => [`[...${x}].map(([k, l]) => k + l.map(e => "n" in e ? e.n : e.why).join("+")).join()`, `${x}.get("b")?.map(e => "why" in e).join() ?? "-"`]],
    pushed: ["ROWS.reduce<({ id: number; n: number } | { id: number })[]>((a, r) => { a.push(r.n > 0 ? { id: r.id, n: r.n } : { id: r.id }); return a; }, [])", x => [`${x}.map(e => "n" in e).join()`, `${x}.length`]], keyed: ["Object.entries(ROWS.reduce<Record<string, number>>((a, r) => { a[r.kind] = (a[r.kind] ?? 0) + r.n; return a; }, {})).map(([k, n]) => n > 5 ? { k, n } : { k })", x => [`${x}.map(e => "n" in e).join()`, `${x}.map(e => e.n ?? -1).join()`]],
  };
  for (const [fn, [fold, asks]] of Object.entries(folds)) for (const typed of [0, 1]) for (const where of CONTEXTS)
    await set.addOrSkip(`chain:fold|${fn}|${typed ? "typed" : "plain"}|${where}`, `${NS}${typed ? "interface Row { readonly id: number; readonly kind: string; readonly n: number }\n" : ""}${contexts[where](`const rows${typed ? ": readonly Row[]" : ""} = [{ id: 1, kind: "a", n: 4 }, { id: 2, kind: "b", n: 0 }, { id: 3, kind: "a", n: 7 }];\nconst x = ${fold.replaceAll("ROWS", "rows")};\nresult.emit([${asks("x").map(q => `String(${q})`).join(", ")}]);`)}\n`);
}

// ---- a function without a written result type, whose paths return different things ---------------------------------

const paths = {
  lacking: ["if (n === 0) return { id: 1 };\nreturn { id: 2, n };", { in: `"n" in x`, value: "x.n ?? -1", arm: `"n" in x ? x.n : "none"`, id: "x.id" }],
  wider: ["if (n > 0) return { id: 2, n };\nreturn { id: 1, why: \"zero\" };", { in: `"why" in x`, value: `x.why ?? "ok"`, arm: `"why" in x ? x.why : x.n` }],
  tagged: ["if (n === 0) return { ok: false as const, error: \"zero\" };\nreturn { ok: true as const, n };", { flag: "x.ok", arm: "x.ok ? x.n : x.error", in: `"error" in x` }],
  untagged: ["if (n === 0) return { ok: false, error: \"zero\" };\nreturn { ok: true, n };", { flag: "x.ok", value: "x.error ?? x.n", in: `"error" in x` }],
  orNull: ["if (n === 0) return null;\nreturn { id: 2, n };", { value: "x?.n ?? -1", isNull: "x === null", truthy: "x ? x.id : 0" }],
  orUndefined: ["if (n === 0) return;\nreturn { id: 2, n };", { value: "x?.n ?? -1", isUndefined: "x === undefined" }],
  orNullLacking: ["if (n === 0) return null;\nif (n > 5) return { id: 1 };\nreturn { id: 2, n };", { value: "x?.n ?? -1", arm: `x !== null && "n" in x ? x.n : "none"`, id: "x?.id" }],
  scalar: ["if (n === 0) return \"zero\";\nreturn n;", { typeof: "typeof x", arm: `typeof x === "number" ? x + 1 : x.length` }],
  threeScalars: ["if (n === 0) return null;\nif (n > 5) return \"big\";\nreturn n;", { typeof: "typeof x", value: `x ?? "none"`, text: "`${x}`" }],
  numberOrObject: ["if (n === 0) return 0;\nreturn { id: 2, n };", { typeof: "typeof x", arm: `typeof x === "number" ? x : x.n` }],
  textOrList: ["if (n === 0) return \"none\";\nreturn [n, n + 1];", { length: "x.length", isArray: "Array.isArray(x)", arm: `typeof x === "string" ? x : x.join("+")` }],
  emptyList: ["if (n === 0) return [];\nreturn [{ id: 2, n }];", { length: "x.length", first: "x[0]?.n ?? -1", at: "x.at(-1)?.id ?? 0" }],
  listsDiffer: ["if (n === 0) return [{ id: 1 }];\nreturn [{ id: 2, n }];", { in: `x[0] !== undefined && "n" in x[0]`, count: "x.length", id: "x[0]?.id" }],
  caught: ["try {\nif (n === 0) throw new Error(\"zero\");\nreturn { ok: true as const, n };\n} catch (e) {\nreturn { ok: false as const, error: e instanceof Error ? e.message : String(e) };\n}", { flag: "x.ok", arm: "x.ok ? x.n : x.error", in: `"n" in x` }],
  finallyKept: ["let steps = 0;\ntry {\nsteps++;\nif (n === 0) return { steps };\nreturn { steps, n };\n} finally {\nsteps += 10;\n}", { value: "x.n ?? -1", steps: "x.steps", in: `"n" in x` }],
  switched: ["switch (n) {\ncase 0: return { k: \"zero\" as const };\ncase 4: return { k: \"four\" as const, n };\ndefault: return { k: \"more\" as const, n, over: n - 4 };\n}", { tag: "x.k", arm: `x.k === "more" ? x.over : x.k === "four" ? x.n : "z"`, in: `"over" in x` }],
  looped: ["for (const one of [0, 4]) if (one === n) return { found: one };\nreturn { found: null, asked: n };", { value: "x.found ?? -1", isNull: "x.found === null", in: `"asked" in x` }],
  local: ["const base = { id: 1 };\nif (n === 0) return base;\nconst more = { ...base, n };\nreturn more;", { in: `"n" in x`, arm: `"n" in x ? x.n : "none"`, id: "x.id" }],
  chosen: ["return n > 5 ? { id: 1, big: true } : n > 0 ? { id: 2, n } : { id: 3 };", { in: `"n" in x`, value: "x.big ?? x.n ?? \"-\"", id: "x.id" }],
  shorthandNull: ["const why = n === 0 ? \"zero\" : null;\nconst first = n > 5 ? { n } : undefined;\nreturn { why, first };", { value: `x.why ?? "ok"`, inner: "x.first?.n ?? -1", isNull: "x.why === null" }],
};
const forms = {
  declared: b => [`function make(n: number) {\n${b}\n}`, a => `make(${a})`], arrow: b => [`const make = (n: number) => {\n${b}\n};`, a => `make(${a})`], method: b => [`class Maker {\nmake(n: number) {\n${b}\n}\n}\nconst maker = new Maker();`, a => `maker.make(${a})`], fixed: b => [`class Maker {\nstatic make(n: number) {\n${b}\n}\n}`, a => `Maker.make(${a})`],
  member: b => [`const maker = { make(n: number) {\n${b}\n} };`, a => `maker.make(${a})`], generic: b => [`function make<T extends { n: number }>(from: T) {\nconst n = from.n;\n${b}\n}`, a => `make({ n: ${a} })`], curried: b => [`const maker = () => (n: number) => {\n${b}\n};\nconst make = maker();`, a => `make(${a})`],
  passed: b => [`const run = <T>(f: (n: number) => T, n: number): T => f(n);\nconst make = (n: number) => run(n => {\n${b}\n}, n);`, a => `make(${a})`], defaulted: b => [`function make(n = 0, others: number[] = []) {\n${b}\n}`, a => `make(${a})`], nested: b => [`function make(n: number) {\nconst inner = () => {\n${b}\n};\nreturn inner();\n}`, a => `make(${a})`],
  generator: b => [`function* each(n: number) {\nyield (() => {\n${b}\n})();\n}\nconst first = <T>(all: Iterable<T>): T => { for (const one of all) return one; throw new Error("none"); };`, a => `first(each(${a}))`],
};
const calls = {
  each: (c, q) => `const A = [];\nfor (const n of [4, 0, 7]) { const x = ${c("n")}; result.emit(String(${q})); }`.replace("const A = [];\n", ""),
  mapped: (c, q) => `result.emit([4, 0, 7].map(n => ${c("n")}).map(x => String(${q})).join());`,
  held: (c, q) => `const all = [${c(4)}, ${c(0)}, ${c(7)}];\nresult.emit(all.map(x => String(${q})).join());`,
  boxed: (c, q) => `const box = { x: ${c(0)}, y: ${c(4)} };\nfor (const x of [box.x, box.y]) result.emit(String(${q}));`,
  changed: (c, q) => `let x = ${c(4)};\nresult.emit(String(${q}));\nx = ${c(0)};\nresult.emit(String(${q}));`,
  chosen: (c, q) => `const x = ns.length > 5 ? ${c(4)} : ${c(0)};\nresult.emit(String(${q}));`,
  typed: (c, q) => `const show = (x: ReturnType<typeof make>): string => String(${q});\nresult.emit([show(${c(4)}), show(${c(0)})].join());`,
  keyed: (c, q) => `const by = new Map([4, 0].map(n => [n, ${c("n")}] as const));\nfor (const [n, x] of by) result.emit(\`\${n}:\${${q}}\`);`,
};
async function results(set) {
  const C = Object.keys(calls), F = Object.keys(forms); let i = 0;
  for (const [pn, [body, asks]] of Object.entries(paths)) for (const fn of F) for (const [qi, qn] of Object.keys(asks).entries()) for (const cn of [C[i % C.length], C[(i * 3 + qi + 1) % C.length]]) {
    const where = CONTEXTS[i++ % CONTEXTS.length], [make, call] = forms[fn](body);
    if (cn === "typed" && !/\bmake = |function make/.test(make)) continue;
    // A class cannot stand where a function is refused one: the declaration goes before the context every second time.
    const [outside, inside] = i % 2 === 0 || fn === "fixed" ? [make, ""] : ["", make + "\n"];
    await set.addOrSkip(`result:${pn}|${fn}|${cn}|${qn}|${outside ? "outside" : "inside"}|${where}`, `${NS}${outside}\n${contexts[where](inside + calls[cn](call, asks[qn]))}\n`);
  }
  // The same paths through a promise.
  for (const [pn, [body, asks]] of Object.entries(paths)) for (const [an, make] of Object.entries({ async: `async function make(n: number) {\n${body}\n}`, awaited: `async function make(n: number) {\nawait Promise.resolve();\n${body}\n}`, arrow: `const make = async (n: number) => {\n${body}\n};` })) for (const [wn, use] of Object.entries({
    each: q => `for (const n of [4, 0, 7]) { const x = await make(n); result.emit(String(${q})); }`, all: q => `const all = await Promise.all([4, 0, 7].map(n => make(n)));\nresult.emit(all.map(x => String(${q})).join());`, tuple: q => `const [one, two] = await Promise.all([make(4), make(0)]);\nfor (const x of [one, two]) result.emit(String(${q}));`, then: q => `result.emit(await make(0).then(x => String(${q})));`,
  })) { const Q = Object.keys(asks), qn = Q[i++ % Q.length]; await set.addOrSkip(`result:${pn}|promise-${an}|${wn}|${qn}`, `${make}\nasync function main(): Promise<void> {\n${use(asks[qn])}\n}\nawait main();\n`); }
}

// ---- errors: classes with members, causes, and what is thrown again ------------------------------------------------

const errorKinds = {
  plain: ["", n => `new Error("bad ${n}")`, "Error", { message: "e.message", name: "e.name", text: "String(e)" }],
  member: ["class Bad extends Error {\nconstructor(message: string, readonly code: number) { super(message); this.name = \"Bad\"; }\n}", n => `new Bad("bad", ${n})`, "Bad", { message: "e.message", name: "e.name", code: "e.code", text: "String(e)", in: `"code" in e` }],
  optional: ["class Bad extends Error {\nconstructor(message: string, readonly at?: { line: number; column?: number }) { super(message); }\n}", n => n === 0 ? `new Bad("bad")` : `new Bad("bad", { line: ${n} })`, "Bad", { line: "e.at?.line ?? -1", column: "e.at?.column ?? -1", absent: "e.at === undefined", name: "e.name", asObject: `"column" in (e.at ?? {})` }],
  field: ["class Bad extends Error {\noverride name = \"Bad\";\ncode = 0;\nreadonly notes: string[] = [];\nwith(code: number): this { this.code = code; this.notes.push(`c${code}`); return this; }\n}", n => `new Bad("bad").with(${n})`, "Bad", { code: "e.code", notes: "e.notes.join()", name: "e.name", text: "`${e}`" }],
  derived: ["class Base extends Error { kind = \"base\"; }\nclass Bad extends Base {\noverride kind = \"bad\";\nconstructor(readonly code: number | string) { super(`bad ${code}`); }\n}", n => n === 0 ? `new Bad("zero")` : `new Bad(${n})`, "Bad", { kind: "e.kind", typeof: "typeof e.code", message: "e.message", base: "e instanceof Base" }],
  caused: ["", n => `new Error("outer", { cause: new Error("inner ${n}") })`, "Error", { cause: `e.cause instanceof Error ? e.cause.message : "none"`, has: `e.cause !== undefined`, none: `e.cause === undefined` }],
  causedObject: ["", n => `new Error("outer", { cause: { code: ${n} } })`, "Error", { cause: `typeof e.cause === "object" && e.cause !== null && "code" in e.cause ? String(e.cause.code) : "none"`, typeof: "typeof e.cause" }],
  causedMember: ["class Bad extends Error {\nconstructor(message: string, readonly code: number, options?: ErrorOptions) { super(message, options); }\n}", n => n === 0 ? `new Bad("bad", 0)` : `new Bad("bad", ${n}, { cause: new TypeError("inner") })`, "Bad", { cause: `e.cause instanceof TypeError ? e.cause.message : "none"`, has: "e.cause !== undefined", code: "e.code" }],
  range: ["", n => `new RangeError("range ${n}")`, "RangeError", { name: "e.name", isError: "e instanceof Error", isType: "e instanceof TypeError", text: "String(e)" }],
  info: ["class Bad<T> extends Error {\nconstructor(readonly info: T) { super(\"bad\"); }\n}", n => `new Bad(${n === 0 ? `{ id: 1 }` : `{ id: 2, n: ${n} }`})`, "Bad", { info: `JSON.stringify(e.info)`, message: "e.message" }],
};
const throwing = {
  direct: t => `throw ${t};`, inner: t => `const go = () => { throw ${t}; };\ngo();`, rethrown: t => `try { throw ${t}; } catch (e) { throw e; }`, finally: t => `let n = 0;\ntry { throw ${t}; } finally { n++; }`,
  narrowed: t => `try { throw ${t}; } catch (e) { if (e instanceof Error) throw e; throw new Error("other"); }`, held: t => `const e = ${t};\nif (ns.length > 0) throw e;`, twice: t => `try { try { throw ${t}; } catch (e) { throw e; } finally { ns.length; } } catch (e) { throw e; }`, callback: t => `[1].forEach(() => { throw ${t}; });`,
};
const handled = {
  instance: (T, q) => `if (e instanceof ${T}) result.emit(String(${q}));\nelse result.emit("other");`, guard: (T, q) => `if (!(e instanceof ${T})) throw e;\nresult.emit(String(${q}));`, chosen: (T, q) => `result.emit(e instanceof ${T} ? String(${q}) : "other");`, passed: (T, q) => `const show = (e: ${T}): string => String(${q});\nresult.emit(e instanceof ${T} ? show(e) : "other");`,
  wrapped: (T, q) => `const w = new Error("wrapped", { cause: e });\n{ const e = w.cause; result.emit(e instanceof ${T} ? String(${q}) : "other"); }`, listed: (T, q) => `const all: unknown[] = [e, "text", null];\nfor (const e of all) result.emit(e instanceof ${T} ? String(${q}) : typeof e);`, returned: (T, q) => `const made = e instanceof ${T} ? { ok: false as const, e } : { ok: true as const };\nresult.emit(made.ok ? "ok" : String((({ e }) => ${q})(made)));`,
};
async function errors(set) {
  const H = Object.keys(handled), W = Object.keys(throwing); let i = 0;
  for (const [kn, [make, value, T, asks]] of Object.entries(errorKinds)) for (const qn of Object.keys(asks)) for (const n of [0, 4]) {
    const type = kn === "info" ? "Bad" : T;
    for (const wn of W) { const hn = H[i % H.length], where = CONTEXTS[i++ % CONTEXTS.length], q = asks[qn];
      await set.addOrSkip(`error:${kn}|${wn}|${hn}|${qn}|${n}|${where}`, `${NS}${make}\n${contexts[where](`try {\n${throwing[wn](value(n))}\n} catch (e) {\n${handled[hn](type === "Bad" && kn === "info" && hn === "passed" ? "Bad<unknown>" : type, q).replaceAll("instanceof Bad<unknown>", "instanceof Bad")}\n}`)}\n`); }
    for (const [an, use] of Object.entries({
      awaited: v => `const go = async () => { throw ${v}; };\ntry { await go(); } catch (e) {`, later: v => `const go = async () => { await Promise.resolve(); throw ${v}; };\ntry { await go(); } catch (e) {`, rethrown: v => `const go = async () => { try { await Promise.reject(${v}); } catch (e) { throw e; } finally { await Promise.resolve(); } };\ntry { await go(); } catch (e) {`, all: v => `const go = async (n: number) => { if (n > 1) throw ${v}; return n; };\ntry { await Promise.all([1, 2].map(go)); } catch (e) {`, settled: v => `const go = async (n: number) => { if (n > 1) throw ${v}; return n; };\nfor (const s of await Promise.allSettled([1, 2].map(go))) if (s.status === "rejected") { const e: unknown = s.reason;`,
    })) { const hn = H[i++ % H.length]; if (hn === "guard" && an === "settled") continue; await set.addOrSkip(`error:${kn}|async-${an}|${hn}|${qn}|${n}`, `${NS}${make}\nasync function main(): Promise<void> {\n${use(value(n))}\n${handled[hn](type, asks[qn]).replaceAll(kn === "info" ? "(e: Bad)" : "\0", "(e: Bad<unknown>)")}\n}\n}\nawait main();\n`); }
  }
  // One catch over errors of several classes, told apart by what they have.
  for (const where of CONTEXTS) for (const [n, ask] of [`e instanceof Coded ? e.code : e instanceof Located ? e.line ?? -1 : e instanceof Error ? e.message : String(e)`, `e instanceof Error && "code" in e ? "coded" : "other"`, `e instanceof Coded || e instanceof Located ? e.name : "plain"`].entries())
    await set.addOrSkip(`error:several|${n}|${where}`, `${NS}class Coded extends Error {\nconstructor(readonly code: number) { super("coded"); }\n}\nclass Located extends Error {\nconstructor(readonly line?: number) { super("located"); this.name = "Located"; }\n}\n${contexts[where](`const throws = [() => { throw new Coded(3); }, () => { throw new Located(); }, () => { throw new Located(5); }, () => { throw new Error("plain"); }];\nfor (const go of throws) try { go(); } catch (e) { result.emit(String(${ask})); }`)}\n`);
}

// ---- tuples: returned, taken apart with a rest, spread into calls, with positions that may be missing --------------

const tuples = {
  pair: ["[string, number]", `["a", 4]`, `["b", 0]`], optional: ["[string, number?]", `["a", 4]`, `["b"]`], undefinedAt: ["[string, number | undefined]", `["a", 4]`, `["b", undefined]`], nullAt: ["[string, number | null]", `["a", 4]`, `["b", null]`], union: ["[string, number | string]", `["a", 4]`, `["b", "t"]`], rest: ["[string, ...number[]]", `["a", 4, 5]`, `["b"]`], optionalTwo: ["[string, number?, boolean?]", `["a", 4, true]`, `["b", 1]`],
  objects: ["[string, { n: number; k?: string }]", `["a", { n: 4, k: "z" }]`, `["b", { n: 0 }]`], eitherLength: ["[string] | [string, number]", `["a", 4]`, `["b"]`], tagged: [`["n", number] | ["s", string]`, `["n", 4]`, `["s", "t"]`], readonly: ["readonly [string, number?]", `["a", 4]`, `["b"]`], named: ["[key: string, count?: number]", `["a", 4]`, `["b"]`],
};
const takes = {
  length: t => `result.emit(${t}.length);`, two: (t, tn) => tn === "eitherLength" ? null : `const [k, n] = ${t};\nresult.emit(\`\${k}\${n}\`);`, defaulted: (t, tn) => /^(pair|nullAt|objects|tagged|eitherLength)$/.test(tn) ? null : `const [k, n = 9] = ${t};\nresult.emit(\`\${k}\${n}\`);`, restOf: t => `const [k, ...others] = ${t};\nresult.emit(\`\${k}\${others.length}\${JSON.stringify(others)}\`);`, second: t => `result.emit(String(${t}[1] ?? "none"));`, absent: t => `result.emit(${t}[1] === undefined);`, printed: t => `result.emit(JSON.stringify(${t}));`, joined: (t, tn) => tn === "objects" ? null : `result.emit(${t}.join("/"));`,
  typeof: t => `result.emit(typeof ${t}[1]);`, spreadCall: (t, tn) => /^(eitherLength|tagged)$/.test(tn) ? null : `const show = (k: string, ...others: unknown[]): string => \`\${k}\${others.length}\`;\nresult.emit(show(...${t}));`, spreadList: t => `const longer = [0, ...${t}];\nresult.emit(longer.length);`, copied: (t, tn) => `const c${tn === "readonly" ? "" : ": T"} = [...${t}];\nresult.emit(\`\${c.length}\${c[0]}\`);`, looped: t => `for (const one of ${t}) result.emit(typeof one);`, mapped: t => `result.emit(${t}.map(one => typeof one).join());`, isIn: t => `result.emit([1 in ${t}, 0 in ${t}]);`, entries: t => `for (const [i, one] of ${t}.entries()) result.emit(\`\${i}\${typeof one}\`);`,
};
const gives = {
  constant: (T, v, w) => [`const t: T = ${w};`, "t"], returned: (T, v, w) => [`const give = (n: number): T => n > 0 ? ${v} : ${w};\nconst t = give(ns.length - 2);`, "t"], paths: (T, v, w) => [`function give(n: number): T {\nif (n > 5) return ${v};\nreturn ${w};\n}`, "give(1)"], inMap: (T, v, w) => [`const m = new Map<string, T>([["x", ${v}], ["y", ${w}]]);\nconst t = m.get("y")!;`, "t"], inList: (T, v, w) => [`const l: T[] = [${v}, ${w}];\nconst t = l[1]!;`, "t"], pushed: (T, v, w) => [`const l: T[] = [];\nl.push(${v}); l.push(${w});\nconst t = l[1]!;`, "t"], mapped: (T, v, w) => [`const l = ns.map((n): T => n === 1 ? ${v} : ${w});\nconst t = l[1]!;`, "t"], member: (T, v, w) => [`const o: { t: T } = { t: ${v} };\no.t = ${w};`, "o.t"], argument: (T, v, w) => [`const same = (t: T): T => t;\nconst t = same(${w});`, "t"], generic: (T, v, w) => [`const same = <X>(x: X): X => x;\nconst t: T = same<T>(${w});`, "t"], variable: (T, v, w) => [`let t: T = ${v};\nif (ns.length > 1) t = ${w};`, "t"], full: (T, v) => [`const t: T = ${v};`, "t"],
};
async function tupleForms(set) {
  let i = 0;
  for (const [tn, [T, v, w]] of Object.entries(tuples)) for (const [gn, give] of Object.entries(gives)) for (const [un, take] of Object.entries(takes)) {
    if (tn === "eitherLength" && /^(constant|full|member)$/.test(gn)) continue; // TypeScript knows which it is.
    const where = CONTEXTS[i++ % CONTEXTS.length], [make, t] = give(T, v, w), text = take(t, tn);
    if (text !== null) await set.addOrSkip(`tuple:${tn}|${gn}|${un}|${where}`, `type T = ${T};\n${NS}${contexts[where](`${make}\n${text}`)}\n`);
  }
  // Without a written type: as const, parameters by position, and entries taken apart.
  const loose = {
    asConst: `const t = ["a", 4] as const;\nconst [k, n] = t;\nresult.emit(\`\${k}\${n}\${t.length}\`);`, asConstMixed: `const give = (n: number) => n > 1 ? ["n", n] as const : ["none"] as const;\nfor (const n of ns) { const t = give(n); result.emit(\`\${t.length}\${t[0]}\${t[0] === "n" ? t[1] : "-"}\`); }`, inferred: `const give = (n: number) => { if (n > 1) return ["n", n] as const; return ["s", "one"] as const; };\nfor (const n of ns) { const [k, x] = give(n); result.emit(k === "n" ? x + 1 : x.length); }`,
    parameters: `const f = (k: string, n = 3, on?: boolean): string => \`\${k}\${n}\${on}\`;\nconst a: Parameters<typeof f> = ["a"];\nconst b: Parameters<typeof f> = ["b", undefined, true];\nresult.emit([f(...a), f(...b), a.length, b.length].join());`, restParameters: `const f = (...[k, n = 3]: [string, number?]): string => \`\${k}\${n}\`;\nresult.emit([f("a"), f("b", 1), f("c", undefined)].join());`, forwarded: `const f = (k: string, n?: number): string => \`\${k}\${n ?? "-"}\`;\nconst wrap = <A extends unknown[]>(g: (...a: A) => string) => (...a: A): string => \`\${a.length}\${g(...a)}\`;\nresult.emit([wrap(f)("a"), wrap(f)("b", 1)].join());`,
    entries: `const l = Object.entries({ a: 4, b: 0 }).map(([k, n]) => n > 0 ? [k, n] as const : [k] as const);\nresult.emit(l.map(t => t.length).join());\nresult.emit(l.map(([k, n]) => \`\${k}\${n ?? "-"}\`).join());`, fromEntries: `const l: [string, number | null][] = ns.map(n => [\`k\${n}\`, n > 1 ? n : null]);\nconst o = Object.fromEntries(l);\nresult.emit([Object.keys(o).join(), o["k1"] === null, o["k2"] ?? -1].join());`, swapped: `let [a, b]: [number | string, number | string] = [1, "two"];\n[a, b] = [b, a];\nresult.emit([typeof a, typeof b].join());`, sorted: `const l: [string, number?][] = [["b"], ["a", 4], ["c", 1]];\nl.sort((x, y) => (y[1] ?? -1) - (x[1] ?? -1));\nresult.emit(l.map(t => \`\${t[0]}\${t.length}\`).join());`, folded: `const [low, high] = [4, 0, 7].reduce<[number | null, number | null]>(([l, h], n) => [l === null || n < l ? n : l, h === null || n > h ? n : h], [null, null]);\nresult.emit([low, high].join());`, grown: `const t: [string, number?] = ["a"];\nresult.emit(t.length);\nt[1] = 5;\nresult.emit([t.length, t[1]].join());`,
  };
  for (const [ln, text] of Object.entries(loose)) for (const where of CONTEXTS) await set.addOrSkip(`tuple:loose|${ln}|${where}`, `${NS}${contexts[where](text)}\n`);
}

// ---- lists joined, and changed before, between and after ----------------------------------------------------------

async function joinedLists(set) {
  // What a list gets at each of three times: objects of its own members, of others, or none.
  const gets = { none: () => "", same: (l, at) => `${l}.push({ id: ${at}, ${l === "b" ? "b" : "a"}: ${at} });\n`, other: (l, at) => `${l}.push({ id: ${at}, c: "t${at}" });\n` };
  // The join of a and b: the line that makes it, and the list that holds it.
  const joins = { pushed: ["a.push(...b);", "a"], unshifted: ["a.unshift(...b);", "a"], spread: ["const z = [...a, ...b];", "z"], concat: ["const z = a.concat(b);", "z"], sliced: ["const z = [...a, ...b.slice()];", "z"], literal: ["const z = [...b, { id: 9, d: true }];", "z"], item: ["a.push(b[0]!);", "a"], oneSpread: ["const z = [...b];", "z"] };
  const reads = { direct: l => ["", l], named: l => [`const n = ${l};\n`, "n"], passed: l => ["const all = <T>(l: T[]): T[] => l;\n", `all(${l})`], copied: l => [`const n = [...${l}];\n`, "n"], held: l => [`const box = { l: ${l} };\n`, "box.l"], late: l => [`const all = () => ${l};\n`, "all()"] };
  const asks = { in: `"b" in x`, other: `"c" in x`, member: "x.id", optional: "`${x.b ?? \"-\"}${x.c ?? \"-\"}`", narrowed: `"b" in x ? x.b : -x.id` };
  const ends = { looped: (l, q) => `for (const x of ${l}) result.emit(String(${q}));`, mapped: (l, q) => `result.emit(${l}.map(x => String(${q})).join());` };
  const T = "{ id: number; a?: number; b?: number; c?: string; d?: boolean }", G = Object.keys(gets); let i = 0;
  for (const typed of ["open", "declared"]) for (const [jn, [join, into]] of Object.entries(joins)) for (const who of ["b", "a", "both"]) for (const before of G) for (const between of G) for (const after of G) {
    // "between": after a name for the list was taken, before the join.
    if (who !== "b" && before !== "none" && between !== "none") continue;
    const change = (g, at) => (who === "a" ? ["a"] : who === "b" ? ["b"] : ["a", "b"]).map((l, k) => gets[g](l, at + k)).join("");
    if (jn === "concat" && typed === "open") continue; // TypeScript refuses it.
    const R = Object.keys(reads).filter(r => typed === "declared" || r !== "late"), of = /^(literal|oneSpread)$/.test(jn) ? ["b"] : ["a", "b"], gives = l => (who === l || who === "both") && of.includes(l);
    // Whether the joined list's type has c: from what either list had at the join, or what a got since where it is the joined one.
    const c = (gives("a") || gives("b")) && [before, between].includes("other") || into === "a" && gives("a") && after === "other";
    for (const [qi, qn] of Object.keys(asks).entries()) for (const rn of who === "b" && typed === "open" ? R : [R[(i + qi) % R.length]]) {
      const en = i % 3 === 0 ? "mapped" : "looped", where = CONTEXTS[i++ % CONTEXTS.length], [name, l] = reads[rn](into);
      // TypeScript refuses these: a member of a list from slice, and the else of a test that holds for every object.
      if (typed === "open" && (jn === "sliced" && qn === "optional" || jn === "oneSpread" && qn === "narrowed")) continue;
      if (typed === "declared" && i % 3 !== 0 || /^(optional|other)$/.test(qn) && typed === "open" && (!c || rn === "passed" && qn === "optional")) continue;
      const t = typed === "declared" ? `: ${T}[]` : "";
      await set.addOrSkip(`later:${typed}|${jn}|${who}|${before}-${between}-${after}|${rn}|${qn}|${en}|${where}`, `${contexts[where](`const a${t} = []; const b${t} = [];\na.push({ id: 1, a: 1 }); b.push({ id: 2, b: 2 });\n${change(before, 3)}${between === "none" ? "" : `const count = b.length;\n${change(between, 5)}if (count > 9) result.emit(count);\n`}${join}\n${change(after, 7)}${name}${ends[en](l, asks[qn])}`)}\n`);
    }
  }
}

export async function made() {
  const set = new Programs();
  for (const family of [chains, results, errors, tupleForms, joinedLists]) await family(set);
  if (set.skipped > 0) console.log(`${set.skipped} left out: they fail on Node`);
  return set.list;
}
