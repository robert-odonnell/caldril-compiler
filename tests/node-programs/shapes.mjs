// Shapes that the other sets lack, most of them in callbacks: assignment operators with a narrowed value,
// pairs that become a dictionary or a Map, arms of different types, spreads with later members, and whole small programs.
// The first four follow faults that Caldril once had in one place each; here each is tried in many.
import { Programs } from "./node.mjs";

/** The places an expression of type D is written in: what declares it, and how it is then read. */
const places = {
  declared: (D, x) => [`const o: ${D} = ${x};`, "o"],
  returned: (D, x) => [`function make(): ${D} { return ${x}; }\nconst o = make();`, "o"],
  arrow: (D, x) => [`const make = (): ${D} => (${x});\nconst o = make();`, "o"],
  argument: (D, x) => [`function same(v: ${D}): ${D} { return v; }\nconst o = same(${x});`, "o"],
  member: (D, x) => [`const w: { d: ${D} } = { d: ${x} };`, "w.d"],
  assigned: (D, x) => [`let o: ${D};\no = ${x};`, "o"],
  field: (D, x) => [`class Held { d: ${D} = ${x}; }\nconst h = new Held();`, "h.d"],
  mapTyped: (D, x) => [`const l = ns.map((q): ${D} => (${x}));`, "l[0]"],
  mapContext: (D, x) => [`const l: (${D})[] = ns.map(q => (${x}));`, "l[0]"],
  mapBlock: (D, x) => [`const l: (${D})[] = ns.map(q => { return ${x}; });`, "l[1]"],
  mapFunction: (D, x) => [`const l: (${D})[] = ns.map(function (q) { return ${x}; });`, "l[1]"],
  mapMember: (D, x) => [`const l: { id: number; d: ${D} }[] = ns.map(q => ({ id: q, d: ${x} }));`, "l[1].d"],
  flatMap: (D, x) => [`const l: (${D})[] = ns.flatMap((q): (${D})[] => [${x}]);`, "l[1]"],
  arrayFrom: (D, x) => [`const l: (${D})[] = Array.from({ length: 2 }, (): ${D} => (${x}));`, "l[1]"],
  pushed: (D, x) => [`const l: (${D})[] = [];\nns.forEach(q => { l.push(${x}); });`, "l[1]"],
  mapSet: (D, x) => [`const held = new Map<number, ${D}>();\nfor (const q of ns) held.set(q, ${x});`, "[...held.values()][1]"],
  reduced: (D, x) => [`const l = ns.reduce<(${D})[]>((a, q) => [...a, ${x}], []);`, "l[1]"],
  asynced: (D, x) => [`const l = await Promise.all(ns.map(async (q): Promise<${D}> => (${x})));`, "l[1]"],
  generic: (D, x) => [`function run<X>(f: (q: number) => X): X { return f(1); }\nconst o = run<${D}>(q => (${x}));`, "o"],
  method: (D, x) => [`class Maker { make(): ${D} { return ${x}; } }\nconst o = new Maker().make();`, "o"],
};
const PLACES = Object.keys(places);
const text = (D, v) => /Map</.test(D) ? `[...${v}].map(([k, v]) => k + ":" + JSON.stringify(v ?? null)).join()` : /^(Readonly)?Set</.test(D) ? `[...${v}].map(v => String(v)).join()` : null;
const NS = `const ns: number[] = [1, 2];\nconst ks: string[] = ["a", "bb"];\n`;

/** target op= value, the value narrowed, chosen or called. */
async function assignments(set) {
  // The target's type and starts; the value's own type, a wider one it is narrowed from, and the test that narrows it.
  const kinds = [
    { n: "strNull", L: "string | null", S: ["null", '"k"'], N: "string", W: "string | undefined", V: ['"a"', '"b"'], g: x => `${x} !== undefined`, ops: ["??=", "="] },
    { n: "strUndef", L: "string | undefined", S: ["undefined", '"k"'], N: "string", W: "string | null", V: ['"a"', '"b"'], g: x => `${x} !== null`, ops: ["??=", "="] },
    { n: "numTypeof", L: "number | null", S: ["null", "7"], N: "number", W: "number | string", V: ["4", "5"], g: x => `typeof ${x} === "number"`, ops: ["??=", "="] },
    { n: "wide", L: "number | string | null", S: ["null", '"k"'], N: "number", W: "number | null", V: ["4", "5"], g: x => `${x} !== null`, ops: ["??=", "="] },
    { n: "obj", L: "{ n: number } | null", S: ["null", "{ n: 7 }"], N: "{ n: number }", W: "{ n: number } | undefined", V: ["{ n: 4 }", "{ n: 5 }"], g: x => x, ops: ["??=", "="] },
    { n: "list", L: "number[] | undefined", S: ["undefined", "[7]"], N: "number[]", W: "number[] | null", V: ["[4]", "[5]"], g: x => `${x} !== null`, ops: ["??=", "="] },
    { n: "literal", L: '"x" | "y" | null', S: ["null", '"y"'], N: '"x" | "y"', W: '"x" | "y" | undefined', V: ['"x"', '"y"'], g: x => `${x} !== undefined`, ops: ["??=", "="] },
    { n: "bool", L: "boolean", S: ["false", "true"], N: "boolean", W: "boolean | undefined", V: ["true", "false"], g: x => `${x} !== undefined`, ops: ["||=", "&&=", "="] },
    { n: "boolNull", L: "boolean | null", S: ["null", "false"], N: "boolean", W: "boolean | string", V: ["true", "false"], g: x => `typeof ${x} === "boolean"`, ops: ["??=", "="] },
    { n: "objAnd", L: "{ n: number } | undefined", S: ["undefined", "{ n: 7 }"], N: "{ n: number }", W: "{ n: number } | null", V: ["{ n: 4 }", "{ n: 5 }"], g: x => `${x} !== null`, ops: ["||=", "&&="] },
    { n: "num", L: "number", S: ["1"], N: "number", W: "number | undefined", V: ["4", "5"], g: x => `${x} !== undefined`, ops: ["+=", "-=", "*="] },
    { n: "numStr", L: "string", S: ['"k"'], N: "string", W: "number | string", V: ['"a"', '"b"'], g: x => `typeof ${x} === "string"`, ops: ["+="] },
  ];
  const holders = {
    prop: (L, s) => [`const o: { t: ${L} } = { t: ${s} };`, "o.t"], optional: (L, s) => [`const o: { t?: ${L} } = { t: ${s} };`, "o.t"], nested: (L, s) => [`const o: { i: { t: ${L} } } = { i: { t: ${s} } };`, "o.i.t"],
    local: (L, s) => [`let t = ${s} as ${L};`, "t"], entry: (L, s) => [`const r: Record<string, ${L}> = { x: ${s} };`, `r["x"]`], element: (L, s) => [`const a: (${L})[] = [${s}];`, "a[0]"],
    field: (L, s) => [`class Held { t: ${L} = ${s}; }\nconst h = new Held();`, "h.t"],
  };
  const values = {
    prop: k => [`const p: { s: ${k.W} } = { s: ${k.V[0]} };`, "p.s", true], propNested: k => [`const p: { i: { s: ${k.W} } } = { i: { s: ${k.V[0]} } };`, "p.i.s", true],
    readonly: k => [`const p: { readonly s: ${k.W} } = { s: ${k.V[0]} };`, "p.s", true], local: k => [`const s = ${k.V[0]} as ${k.W};`, "s", true],
    destructured: k => [`const { s }: { s: ${k.W} } = { s: ${k.V[0]} };`, "s", true], called: k => [`function s(): ${k.N} { return ${k.V[0]}; }`, "s()", false],
    chosen: k => [`const c = ns.length > 1;`, `(c ? ${k.V[0]} : ${k.V[1]})`, false], chosenNarrowed: k => [`const p: { s: ${k.W} } = { s: ${k.V[0]} };`, `(${k.g("p.s")} ? p.s : ${k.V[1]})`, false],
    defaulted: k => [`const vs: (${k.N})[] = [${k.V[0]}];`, `(vs.at(5) ?? ${k.V[1]})`, false], bang: k => [`const vs: (${k.N})[] = [${k.V[0]}];`, `vs.at(0)!`, false],
  };
  const spots = {
    top: (g, a) => g ? `if (${g}) ${a};` : `${a};`, block: (g, a) => g ? `if (${g}) { ${a}; }` : `{ ${a}; }`, forEach: (g, a) => `[1].forEach(q => { ${g ? `if (${g}) ` : ""}${a}; });`,
    loop: (g, a) => `for (const q of [1]) { ${g ? `if (!(${g})) continue; ` : ""}${a}; }`, called: (g, a) => `function act(): void { ${g ? `if (!(${g})) return; ` : ""}${a}; }\nact();`,
    and: (g, a) => g ? `if (ns.length > 0 && ${g}) ${a};` : `if (ns.length > 0) ${a};`,
  };
  const H = Object.keys(holders), S = Object.keys(spots); let i = 0;
  for (const k of kinds) for (const op of k.ops) for (const start of k.S) for (const [vn, v] of Object.entries(values)) for (const hn of H) {
    if (hn === "optional" && /^[-+*]=/.test(op)) continue;   // TS18048
    const [d1, target] = holders[hn](k.L, start), [d2, value, narrows] = v(k), spot = S[i++ % S.length];
    await set.addOrSkip(`assign:${op}|${k.n}|${hn}|${vn}|${spot}|${start}`, `${NS}${d1}\n${d2}\n${spots[spot](narrows ? k.g(value) : "", `${target} ${op} ${value}`)}\nresult.emit([${k.N === "number[]" ? `${target}?.join()` : /^\{/.test(k.N) ? `${target}?.n` : target} ?? null]);\n`);
  }
}

/** Pairs, from a map, a Map, a dictionary or a generator, that become a dictionary or a Map of the same or a wider value. */
async function pairs(set) {
  const sources = {
    typed: "ks.map((k): [string, number] => [k, k.length])", untyped: "ks.map(k => [k, k.length])", indexed: "ks.map((k, i) => [k, i])", asConst: "ks.map(k => [k, k.length] as const)",
    readonly: "ks.map((k): readonly [string, number] => [k, k.length])", block: "ks.map(k => { return [k, k.length]; })", chosen: `ks.map(k => k === "a" ? [k, 0] : [k, k.length])`, chosenTyped: `ks.map((k): [string, number] => k === "a" ? [k, 0] : [k, k.length])`,
    spreadMap: "[...m]", entries: "m.entries()", map: "m", mapped: "[...m].map(([k, v]) => [k, v + 1])", mappedTyped: "[...m].map(([k, v]): [string, number] => [k, v + 1])", mappedEntry: "[...m.entries()].map(e => e)",
    objectEntries: "Object.entries(r)", objectMapped: "Object.entries(r).map(([k, v]) => [k.toUpperCase(), v * 2])", filtered: `Object.entries(r).filter(([k]) => k !== "a")`, sorted: "[...m].sort((a, b) => b[1] - a[1])", sliced: "[...m].slice(0, 1)",
    literal: `[["a", 1], ["bb", 2]]`, constant: "ps", generated: "gen()", flat: "ks.flatMap((k): [string, number][] => [[k, 1]])", arrayFrom: "Array.from(ks, (k): [string, number] => [k, 1])", generic: "toPairs(ks, k => k.length)",
  };
  const V = ["number", "number | string", "number | undefined", "number | null", "number | string | null"];
  const sinks = [...V.map(v => [`Record<string, ${v}>`, s => `Object.fromEntries(${s})`]), ["JsonValue", s => `Object.fromEntries(${s})`], ["{ [key: string]: JsonValue | undefined }", s => `Object.fromEntries(${s})`],
    ["{ rec: JsonValue }", s => `({ rec: Object.fromEntries(${s}) })`], ...V.map(v => [`Map<string, ${v}>`, s => `new Map(${s})`]), ...V.slice(1, 4).map(v => [`Map<string, ${v}>`, s => `new Map<string, ${v}>(${s})`]), ["ReadonlyMap<string, number | string>", s => `new Map(${s})`]];
  const before = { m: `const m = new Map<string, number>([["a", 1], ["bb", 2]]);`, r: `const r: Record<string, number> = { a: 1, bb: 2 };`, ps: `const ps: [string, number][] = [["a", 1], ["bb", 2]];`,
    "gen\\(": `function* gen(): Generator<[string, number]> { yield ["a", 1]; yield ["bb", 2]; }`, toPairs: `function toPairs<T, V>(xs: readonly T[], f: (x: T) => V): [T, V][] { return xs.map((x): [T, V] => [x, f(x)]); }` };
  let i = 0;
  for (const [sn, s] of Object.entries(sources)) for (const [D, sink] of sinks) for (let n = 0; n < 4; n++) {
    const place = PLACES[(i++ * 7) % PLACES.length], x = sink(s), [d, v] = places[place](D, x);
    const pre = Object.entries(before).filter(([k]) => new RegExp(`(?<!\\w|\\w\\.)${k}(?!\\w)`).test(s)).map(e => e[1]).join("\n");
    await set.addOrSkip(`pairs:${sn}|${D}|${place}`, `${NS}${pre}\n${d}\nresult.emit(${text(D, v) ?? (/Record|\[key/.test(D) ? `Object.entries(${v}).map(([k, v]) => k + ":" + JSON.stringify(v ?? null)).join()` : `JSON.stringify(${v}${D.includes("rec:") ? ".rec" : ""})`)});\n`);
  }
  // Emitted alone and beside a named array.
  for (const [sn, s] of Object.entries(sources)) for (const [en, e] of Object.entries({ alone: x => `result.emit(${x});`, member: x => `result.emit({ n: 1, rec: ${x} });`, beside: x => `result.emit({ ks, rec: ${x} });`, after: x => `result.emit(ks);\nresult.emit(${x});`, callback: x => `ns.forEach(q => { result.emit({ q, rec: ${x} }); });` })) {
    const pre = Object.entries(before).filter(([k]) => new RegExp(`(?<!\\w|\\w\\.)${k}(?!\\w)`).test(s)).map(b => b[1]).join("\n");
    await set.addOrSkip(`pairs:${sn}|emit|${en}`, `${NS}${pre}\n${e(`Object.fromEntries(${s})`)}\n`);
  }
}

/** Arms, defaults and elements of different types, where a wider one is wanted. */
async function arms(set) {
  const T = "{ a?: number; b: number | string }", c = "const c = ns.length > N;";
  const forms = [
    ["prim", "number | string", `c ? 1 : "x"`], ["primNull", "number | null", "c ? 1 : null"], ["primUndef", "number | undefined", "c ? 1 : undefined"], ["nested", "number | string | null", `c ? 1 : ks.length > 5 ? "x" : null`],
    ["obj", T, `c ? { b: 1 } : { b: "x" }`], ["objWider", T, `c ? { b: 1, a: 2 } : { b: "x" }`], ["objNull", `${T} | null`, `c ? { b: 1 } : null`], ["objInside", T, `{ b: c ? 1 : "x" }`], ["objOptional", T, `{ b: 1, a: c ? 2 : undefined }`],
    ["list", "(number | string)[]", `c ? [1] : ["x"]`], ["listEmpty", "number[]", "c ? [1] : []"], ["listMixed", "(number | string)[]", `[...(c ? [1] : []), "x"]`], ["listJoined", "(number | string)[]", "[...ns, ...ks]"], ["listMapped", "(number | string)[]", `ns.map(n => n > 1 ? n : "x")`],
    ["listOfNull", "(number | null)[]", "ns.map(n => n > 1 ? n : null)"], ["listChosen", "readonly (number | string)[]", "c ? [...ns] : [...ks]"], ["tuple", "[string, number | string]", `c ? ["k", 1] : ["k", "x"]`], ["tupleInside", "[string, number | null]", `["k", c ? 1 : null]`],
    ["nullish", "number | string", `ns.at(c ? 0 : 9) ?? "x"`], ["nullishObj", T, `(c ? undefined : v) ?? { b: "x" }`], ["chain", "number | string", `(c ? v : undefined)?.b ?? "x"`], ["chainNull", "number | string | null", `(c ? v : undefined)?.b ?? null`],
    ["spread", T, `c ? { ...v, b: "x" } : v`], ["spreadBoth", T, `{ ...(c ? v : { b: "y" }), a: 3 }`], ["map", "Map<string, number | string>", `c ? new Map<string, number | string>([["a", 1]]) : new Map()`], ["set", "Set<number>", "c ? new Set(ns) : new Set()"], ["setWide", "Set<number | string>", `new Set([...ns, "x"])`],
    ["json", "JsonValue", `c ? { a: [1, null] } : "x"`], ["jsonList", "JsonValue", `c ? ns.map(n => ({ n, s: n > 1 ? "x" : null })) : null`], ["jsonNullish", "JsonValue", `{ n: ns.at(9) ?? null, u: ns.at(9) }`], ["record", "Record<string, number | string>", `c ? { a: 1 } : { a: "x" }`],
    ["literal", '"on" | "off"', `c ? "on" : "off"`], ["fn", "(n: number) => number | string", `c ? (n => n + 1) : (n => "x" + n)`, "(1)"], ["promise", "number | string", `await (c ? Promise.resolve(1) : Promise.resolve("x"))`],
  ];
  for (const [n, D, x, use = ""] of forms) for (const taken of [1, 0]) for (const place of PLACES) {
    if (n === "promise" && place !== "declared" && place !== "assigned" && place !== "member") continue;
    const [d, v] = places[place](D, x);
    const pre = `${c.replace("N", taken ? "1" : "9")}\n${/\bv\b/.test(x) ? `const v: ${T} = { b: 7 };\n` : ""}`;
    const show = use !== "" ? `${v}${use}` : text(D, v) ?? (/b: number/.test(D) ? `[${v}?.b ?? null, ${v}?.a ?? null]`.replaceAll("?.", D.includes("null") ? "?." : ".") : /^JsonValue|Record/.test(D) ? `JSON.stringify(${v})` : D.startsWith("[") ? `\`\${${v}[0]}|\${${v}[1]}\`` : D.endsWith("[]") ? `${v}.map(x => \`\${x}\`).join()` : `[${v} ?? null]`);
    await set.addOrSkip(`arms:${n}|${place}|${taken}`, `${NS}${pre}${d}\nresult.emit(${show});\n`);
  }
}

/** An object that spreads one thing and then writes members of another type over it, or the other way round. */
async function spreads(set) {
  const types = [["number | string", '"r"', "1"], ["number | string", "1", '"r"'], ["string | null", '"r"', "null"], ["string | null", "null", '"r"'], ["number | undefined", "1", "undefined"], ["boolean | string", "true", '"s"'], ["{ n: number } | null", "{ n: 1 }", "null"], ["number[] | string", "[1]", '"s"'], ["number", "1", "2"]];
  const operands = { inline: v => `{ b: ${v} }`, inlineMore: v => `{ a: 5, b: ${v} }`, quoted: v => `{ "b": ${v} }`, chosen: v => `(c ? { b: ${v} } : {})`, chosenBoth: v => `(c ? { b: ${v} } : { a: 6 })`, inner: v => `{ ...{ b: ${v} } }`, variable: () => "v", optional: () => "vo", call: () => "f()", rest: () => "rest" };
  const orders = { over: (s, w) => `{ ...${s}, b: ${w} }`, overWithKey: (s, w) => `{ k: "K", ...${s}, b: ${w} }`, overBetween: (s, w) => `{ ...${s}, b: ${w}, a: 3 }`, twice: (s, w) => `{ ...${s}, ...{ b: ${w} } }`, byKey: (s, w) => `{ ...${s}, ["b"]: ${w} }`, under: (s, w) => `{ b: ${w}, ...${s} }` };
  let i = 0;
  for (const [B, v1, v2] of types) for (const [on, op] of Object.entries(operands)) for (const [rn, order] of Object.entries(orders)) for (const taken of [1, 0]) {
    if (rn === "under" && !["chosen", "chosenBoth", "optional"].includes(on)) continue;   // TS2783: the member is always overwritten
    const T = `{ k?: string; a?: number; b: ${B} }`, place = PLACES[i++ % PLACES.length], x = order(op(v1), v2), [d, v] = places[place]("T", x);
    const pre = [`type T = ${T};`, `const c = ns.length > ${taken ? 1 : 9};`, ...(/\bv\b/.test(x) ? [`const v: { b: ${B} } = { b: ${v1} };`] : []), ...(/\bvo\b/.test(x) ? [`const vo: { b: ${B} } | undefined = c ? { b: ${v1} } : undefined;`] : []),
      ...(/f\(\)/.test(x) ? [`function f(): { a: number; b: ${B} } { return { a: 8, b: ${v1} }; }`] : []), ...(/\brest\b/.test(x) ? [`const { z, ...rest }: { z: number; b: ${B} } = { z: 1, b: ${v1} };`] : [])].join("\n");
    await set.addOrSkip(`later:${rn}|${on}|${place}|${B}=${v1}|${taken}`, `${NS}${pre}\n${d}\nresult.emit([${B.startsWith("{") ? `${v}.b?.n ?? null` : `JSON.stringify(${v}.b ?? null)`}, ${v}.a ?? null, ${v}.k ?? null]);\n`);
  }
}

/** Small scripts over plain data: each at the top, in a function, in a callback and in an async function. */
async function scripts(set) {
  const HEAD = `interface Rel { readonly id: number; readonly type: string; readonly from: string; readonly to: string | null; readonly target: string | null; readonly rationale: string | null; readonly confidence?: number; }
const rels: readonly Rel[] = [
  { id: 1, type: "implements", from: "sym:a:Load", to: "doc:a:VM-1", target: null, rationale: "it loads", confidence: 0.9 },
  { id: 2, type: "verifies", from: "sym:a:LoadTest", to: "doc:a:VM-1", target: null, rationale: null },
  { id: 3, type: "cites", from: "doc:b:notes", to: null, target: "VM-9", rationale: null, confidence: 0 },
  { id: 4, type: "implements", from: "sym:b:Run", to: "doc:a:VM-2", target: null, rationale: "it runs", confidence: 0.5 },
];
`;
  const bodies = {
    wantedSeen: `const want = new Set<string>(["1", "3", "9"]); const seen = new Set<string>(); let count = 0;\nfor (const r of rels) { const id = \`\${r.id}\`; if (!want.has(id) || seen.has(id)) continue; seen.add(id); count++; result.emit({ id, to: r.to === null ? r.target : r.to }); }\nresult.emit([count, ...[...want].filter(x => !seen.has(x))]);`,
    evidenceList: `for (const r of rels) { const ev: string[] = []; if (r.rationale !== null) ev.push(\`\${r.from} :: \${r.rationale}\`); result.emit({ id: r.id, rationale: r.rationale ?? "", ev: ev }); }`,
    groupSets: `const by = new Map<string, Set<string>>();\nfor (const r of rels) { let s = by.get(r.type); if (s === undefined) { s = new Set(); by.set(r.type, s); } s.add(r.from.split(":")[1] ?? ""); }\nresult.emit([...by].map(([k, v]) => ({ k, repos: [...v].sort() })));`,
    groupSetsShort: `const by = new Map<string, Set<string>>();\nfor (const r of rels) by.set(r.type, (by.get(r.type) ?? new Set()).add(r.from));\nresult.emit(Object.fromEntries([...by].map(([k, v]) => [k, [...v]])));`,
    groupHelper: `function groupBy<T, K>(xs: readonly T[], key: (x: T) => K): Map<K, T[]> { const m = new Map<K, T[]>(); for (const x of xs) { const k = key(x); const g = m.get(k); if (g) g.push(x); else m.set(k, [x]); } return m; }\nfor (const [k, g] of groupBy(rels, r => r.type)) result.emit({ k, ids: g.map(r => r.id) });`,
    groupReduce: `const by = rels.reduce<Record<string, number[]>>((a, r) => { (a[r.type] ??= []).push(r.id); return a; }, {});\nresult.emit(by);\nresult.emit(Object.keys(by).length);`,
    countReduce: `const n = rels.reduce((a, r) => { a[r.type] = (a[r.type] ?? 0) + 1; return a; }, {} as Record<string, number>);\nresult.emit(n);`,
    countSorted: `const n: Record<string, number> = {};\nfor (const r of rels) n[r.type] = (n[r.type] ?? 0) + 1;\nresult.emit(Object.fromEntries(Object.entries(n).sort(([a, x], [b, y]) => y - x || (a < b ? -1 : 1))));`,
    countTop: `const n = new Map<string, number>();\nrels.forEach(r => n.set(r.type, (n.get(r.type) ?? 0) + 1));\nconst top = [...n.entries()].sort((a, b) => b[1] - a[1]).slice(0, 2).map(([type, count]) => ({ type, count }));\nresult.emit({ top: top.map(t => ({ type: t.type, count: t.count })) });`,
    tuples: `const edits: [string, string, number][] = [["a", "b", 1], ["c", "d", 2]];\nfor (const [from, to, n] of edits) result.emit({ from, to, n });`,
    tuplesInline: `for (const [from, to] of [["a", "b"], ["c", "d"]]) result.emit(\`\${from}>\${to}\`);`,
    tupleRest: `const rows: Array<[string, ...number[]]> = [["a", 1, 2], ["b"]];\nfor (const [k, ...ns] of rows) result.emit([k, ns.length]);`,
    optionSpread: `const q: string | null = rels[1].rationale;\nconst details = { rationale: "x", ...(q !== null ? { qualification: q } : {}), ...(rels[0].rationale !== null ? { note: rels[0].rationale } : {}) };\nresult.emit(details.rationale);\nresult.emit(Object.keys(details));`,
    optionBuilt: `interface Details { rationale: string; qualification?: string; confidence?: number }\nconst d = (r: Rel): Details => ({ rationale: r.rationale ?? "none", confidence: r.confidence, ...(r.target !== null && { qualification: r.target }) });\nfor (const x of rels.map(d)) result.emit([x.rationale, x.qualification ?? null, x.confidence ?? null]);`,
    optionLater: `interface Details { rationale: string; qualification?: string }\nfor (const r of rels) { const d: Details = { rationale: r.type }; if (r.target !== null) d.qualification = r.target; result.emit([d.rationale, d.qualification ?? "-"]); }`,
    tryEach: `function read(s: string): number { const n = Number(s); if (Number.isNaN(n)) throw new Error(\`not a number: \${s}\`); return n; }\nfor (const s of ["1", "x"]) { try { result.emit(read(s)); } catch (e) { result.emit(e instanceof Error ? e.message : String(e)); } }`,
    tryResult: `type Outcome = { ok: true; value: number } | { ok: false; error: string };\nconst run = (s: string): Outcome => { try { return { ok: true, value: JSON.parse(s) as number }; } catch (e) { return { ok: false, error: e instanceof SyntaxError ? "syntax" : "other" }; } };\nfor (const s of ["4", "{"]) { const o = run(s); result.emit(o.ok ? o.value : o.error); }`,
    parse: `const lines = "VM-1 | loads | MUST\\nVM-2 | runs |\\n\\n".split("\\n").map(l => l.trim()).filter(l => l.length > 0);\nconst rows = lines.map(l => { const [id, text, strength] = l.split("|").map(s => s.trim()); return { id, text, strength: strength === "" ? null : strength }; });\nresult.emit(rows.map(r => ({ id: r.id, text: r.text, strength: r.strength })));`,
    regex: `const text = "see VM-1(2), VM-12 and E-08";\nconst refs = [...text.matchAll(/([A-Z]+)-(\\d+)(?:\\((\\d+)\\))?/g)].map(m => ({ id: m[0], n: Number(m[2]), clause: m.at(3) ?? null }));\nresult.emit(refs.map(r => ({ id: r.id, n: r.n, clause: r.clause })));`,
    regexLoop: `const re = /(\\w+):(\\w+)/g;\nlet m: RegExpExecArray | null;\nwhile ((m = re.exec("a:b c:d")) !== null) result.emit([m.index, m[1], m[2]]);`,
    queue: `const next: Record<string, string[]> = { a: ["b", "c"], b: ["d"], c: ["d"] };\nconst seen = new Set<string>(["a"]); const queue: { key: string; depth: number }[] = [{ key: "a", depth: 0 }];\nwhile (queue.length > 0) { const at = queue.shift(); if (!at) break; result.emit([at.key, at.depth]); for (const k of next[at.key] ?? []) if (!seen.has(k)) { seen.add(k); queue.push({ key: k, depth: at.depth + 1 }); } }`,
    walk: `interface Tree { key: string; children: Tree[] }\nconst t: Tree = { key: "a", children: [{ key: "b", children: [] }, { key: "c", children: [{ key: "d", children: [] }] }] };\nconst walk = (n: Tree, depth = 0): string[] => ["  ".repeat(depth) + n.key, ...n.children.flatMap(c => walk(c, depth + 1))];\nresult.emit(walk(t).join("\\n"));`,
    partition: `function split<T>(xs: readonly T[], test: (x: T) => boolean): [T[], T[]] { const yes: T[] = [], no: T[] = []; for (const x of xs) (test(x) ? yes : no).push(x); return [yes, no]; }\nconst [yes, no] = split(rels, r => r.to !== null);\nresult.emit([yes.length, no.map(r => r.target ?? "-").join()]);`,
    chunk: `function chunk<T>(xs: readonly T[], n: number): T[][] { const out: T[][] = []; for (let i = 0; i < xs.length; i += n) out.push(xs.slice(i, i + n)); return out; }\nresult.emit(chunk(rels.map(r => r.id), 3));`,
    unique: `const uniqueBy = <T, K>(xs: readonly T[], f: (x: T) => K): T[] => [...new Map(xs.map((x): [K, T] => [f(x), x])).values()];\nresult.emit(uniqueBy(rels, r => r.type).map(r => r.id));`,
    index: `const byId = new Map(rels.map(r => [r.id, r]));\nresult.emit([byId.get(3)?.target ?? null, byId.get(9)?.target ?? "gone", byId.size]);`,
    indexTyped: `const byId = new Map<number, Rel>(rels.map((r): [number, Rel] => [r.id, r]));\nresult.emit(byId.get(4)?.from ?? "gone");`,
    indexRecord: `const byId: Record<string, Rel> = Object.fromEntries(rels.map(r => [\`r\${r.id}\`, r]));\nresult.emit([byId["r1"].type, byId["r9"]?.type ?? "gone"]);`,
    memo: `const known = new Map<string, number | null>();\nlet made = 0;\nconst size = (s: string): number | null => { const k = known.get(s); if (k !== undefined) return k; made++; const v = s.length > 1 ? s.length : null; known.set(s, v); return v; };\nresult.emit([size("a"), size("a"), size("bb"), size("bb"), made]);`,
    kinds: `const KINDS = ["implements", "verifies", "cites"] as const;\ntype Kind = typeof KINDS[number];\nconst isKind = (s: string): s is Kind => (KINDS as readonly string[]).includes(s);\nconst n: Record<Kind, number> = { implements: 0, verifies: 0, cites: 0 };\nfor (const r of rels) if (isKind(r.type)) n[r.type]++;\nresult.emit(KINDS.map(k => n[k]));`,
    lookup: `const names = { implements: "code", verifies: "test" } as const;\nresult.emit(rels.map(r => r.type === "implements" || r.type === "verifies" ? names[r.type] : "other"));`,
    switchUnion: `type Shape = { kind: "dot" } | { kind: "line"; length: number } | { kind: "box"; w: number; h?: number };\nconst area = (s: Shape): number => { switch (s.kind) { case "dot": return 0; case "line": return s.length; case "box": return s.w * (s.h ?? s.w); } };\nconst shapes: Shape[] = [{ kind: "dot" }, { kind: "line", length: 3 }, { kind: "box", w: 2 }];\nresult.emit(shapes.map(area));`,
    sortKeys: `const rows = [...rels].sort((a, b) => a.type.localeCompare(b.type) || (b.confidence ?? -1) - (a.confidence ?? -1));\nresult.emit(rows.map(r => r.id));`,
    sortPlain: `const rows = [...rels].sort((a, b) => (a.type < b.type ? -1 : a.type > b.type ? 1 : 0) || b.id - a.id);\nresult.emit(rows.map(r => r.id));`,
    table: `const rows = [["id", "type"], ...rels.map(r => [String(r.id), r.type])];\nconst w = rows[0].map((_, i) => Math.max(...rows.map(r => r[i].length)));\nresult.emit(rows.map(r => r.map((c, i) => c.padEnd(w[i])).join(" ").trimEnd()).join("\\n"));`,
    sets: `const a = new Set(rels.map(r => r.from.split(":")[1])), b = new Set(["b", "c"]);\nresult.emit({ both: [...a].filter(x => b.has(x)), only: [...a].filter(x => !b.has(x)), all: [...new Set([...a, ...b])].sort() });`,
    ends: `const ends = rels.flatMap(r => [r.from, r.to]).filter((x): x is string => x !== null);\nresult.emit([...new Set(ends)].length);\nresult.emit(rels.map(r => r.to ?? r.target).filter(x => x != null));`,
    percent: `const n = rels.filter(r => r.to !== null).length;\nresult.emit(\`\${n} of \${rels.length} (\${(100 * n / rels.length).toFixed(1)}%)\`);\nconst avg = rels.map(r => r.confidence ?? 0).reduce((a, b) => a + b, 0) / rels.length;\nresult.emit(Math.round(avg * 100) / 100);`,
    klass: `class Tally { readonly #n = new Map<string, number>(); add(k: string, by = 1): this { this.#n.set(k, (this.#n.get(k) ?? 0) + by); return this; } get top(): string | null { let best: [string, number] | null = null; for (const e of this.#n) if (best === null || e[1] > best[1]) best = e; return best?.[0] ?? null; } }\nconst t = new Tally();\nfor (const r of rels) t.add(r.type).add("all", 0);\nresult.emit([t.top, new Tally().top]);`,
    generatorJoin: `function* pairsOf<T>(xs: readonly T[]): Generator<[T, T]> { for (let i = 0; i + 1 < xs.length; i++) yield [xs[i], xs[i + 1]]; }\nfor (const [a, b] of pairsOf(rels)) result.emit(a.id * 10 + b.id);`,
    sequence: `const load = async (r: Rel): Promise<string> => { await Promise.resolve(); return r.to ?? \`?\${r.target ?? ""}\`; };\nconst out: string[] = [];\nfor (const r of rels) out.push(await load(r));\nresult.emit(out);\nresult.emit(await Promise.all(rels.map(load)));`,
    settled: `const load = async (r: Rel): Promise<string> => { if (r.to === null) throw new Error(r.target ?? "none"); return r.to; };\nconst done = await Promise.allSettled(rels.map(load));\nresult.emit(done.map(d => d.status === "fulfilled" ? d.value : (d.reason as Error).message));`,
    jsonBuild: `const report: JsonValue = { total: rels.length, rows: rels.map(r => ({ id: r.id, to: r.to, confidence: r.confidence ?? null })), first: rels[0]?.rationale ?? null };\nresult.emit(report);\nresult.emit(JSON.stringify(report, null, 1).split("\\n").length);`,
    jsonRows: `const rows: JsonValue[] = [];\nfor (const r of rels) { const row: Record<string, JsonValue> = { id: r.id }; if (r.target !== null) row["target"] = r.target; if (r.confidence !== undefined) row["c"] = r.confidence; rows.push(row); }\nresult.emit(rows);`,
    dates: `const at = ["2026-12-20T10:00:00Z", "2026-12-23T00:00:00Z"].map(s => new Date(s));\nconst days = (at[1].getTime() - at[0].getTime()) / 86400000;\nresult.emit([days, at[0].toISOString().slice(0, 10), new Date(Math.max(...at.map(d => d.getTime()))).getUTCDate()]);`,
    labelled: `outer: for (const a of rels) { for (const b of rels) { if (b.id <= a.id) continue; if (a.type === b.type) { result.emit([a.id, b.id]); continue outer; } } result.emit(a.id); }`,
    assignAll: `const o: { best?: Rel; last: Rel | null; n: number; names: string } = { last: null, n: 0, names: "" };\nrels.forEach(r => { o.best ??= r; if ((r.confidence ?? 0) > (o.best.confidence ?? 0)) o.best = r; o.last = r; o.n += r.confidence ?? 0; if (r.rationale !== null) o.names += r.rationale; });\nresult.emit([o.best?.id ?? null, o.last?.id ?? null, o.n > 1, o.names]);`,
    defaults: `function find({ type = "implements", limit = 9, from }: { type?: string; limit?: number; from?: string | null } = {}): number[] { return rels.filter(r => r.type === type && (from == null || r.from.startsWith(from))).slice(0, limit).map(r => r.id); }\nresult.emit([find(), find({ limit: 1 }), find({ from: "sym:b" }), find({ type: "cites", from: null })].map(x => x.join()));`,
    pickKeys: `const pick = <T, K extends keyof T>(x: T, keys: readonly K[]): Pick<T, K> => { const out = {} as Pick<T, K>; for (const k of keys) out[k] = x[k]; return out; };\nresult.emit(pick({ a: 1, b: "x" }, ["a"]).a);`,
    joinNull: `result.emit(rels.map(r => [r.id, r.to, r.target].filter(x => x !== null).join("|")));\nresult.emit(rels.map(r => \`\${r.id}\${r.to === null ? "" : " " + r.to}\${r.confidence ? " " + r.confidence : ""}\`));`,
  };
  const wraps = { top: b => b, called: b => `function main(): void {\n${b}\n}\nmain();`, callback: b => `[1].forEach(() => {\n${b}\n});`, async: b => `async function main(): Promise<void> {\n${b}\n}\nawait main();` };
  for (const [n, b] of Object.entries(bodies)) for (const [w, wrap] of Object.entries(wraps)) {
    if (/\bawait /.test(b) && w !== "top" && w !== "async") continue;
    await set.addOrSkip(`script:${n}|${w}`, HEAD + wrap(b) + "\n");
  }
}

export async function shapes() {
  const set = new Programs();
  for (const family of [assignments, pairs, arms, spreads, scripts]) await family(set);
  if (set.skipped > 0) console.log(`${set.skipped} left out: they fail on Node`);
  return set.list;
}
