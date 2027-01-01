// Ordinary code whose values are made in one place, often without a declared type, and read or changed in another:
// what functions and callbacks give back, lists that begin empty, fields that change their kind, and type guards.
import { Programs, contexts } from "./node.mjs";

const START = `const ns: number[] = [1, 2];\nconst base: { b: number } = { b: 7 };\n`;
const places = Object.entries(contexts);

/** Values: the declared type, the value made from a number q, what is read of it, and a change to it. `typed` reads need the declared type. */
const values = {
  record: { D: "{ n: number }", x: q => `{ n: ${q} }`, reads: [e => `${e}.n`], change: e => `${e}.n += 1;` },
  nested: { D: "{ i: { n: number } }", x: q => `{ i: { n: ${q} } }`, reads: [e => `${e}.i.n`], change: e => `${e}.i = { n: 9 };` },
  optional: { D: "{ n: number; s?: string }", x: q => `{ n: ${q} }`, reads: [e => `${e}.n`], typed: [e => `${e}.s ?? "-"`], change: e => `${e}.n = 9;`, typedChange: e => `${e}.s = "z";` },
  copy: { D: "{ b: number; a: number }", x: q => `{ ...base, a: ${q} }`, reads: [e => `${e}.b + ${e}.a`], change: e => `${e}.a += 1;` },
  copyOver: { D: "{ b: number }", x: q => `{ ...base, b: ${q} }`, reads: [e => `${e}.b`], change: e => `${e}.b = 0;` },
  copyText: { D: "{ b: number | string; a?: number }", x: q => `{ ...base, b: "s" + ${q} }`, reads: [e => `${e}.b`], typed: [e => `${e}.a ?? -1`], change: e => `${e}.b = "t";`, typedChange: e => `${e}.b = 4;` },
  chosen: { D: "{ n: number }", x: q => `(${q} > 1 ? { n: ${q} } : { n: 0 })`, reads: [e => `${e}.n`], change: e => `${e}.n += 1;` },
  chosenKeys: { D: "{ n: number; s?: string }", x: q => `(${q} > 1 ? { n: ${q}, s: "t" } : { n: 0 })`, reads: [e => `${e}.n`, e => `${e}.s ?? "-"`], change: e => `${e}.n += 1;` },
  chosenCopy: { D: "{ b: number; a?: number }", x: q => `{ ...(${q} > 1 ? base : { b: 5 }), a: ${q} }`, reads: [e => `${e}.b`, e => `${e}.a ?? -1`], change: e => `${e}.b += 1;` },
  dictionary: { D: "Record<string, number>", x: q => `{ a: ${q} }`, reads: [e => `${e}.a`, e => `Object.keys(${e}).join()`], change: e => `${e}.a = 5;`, typedChange: e => `${e}.z = 5;` },
  entries: { D: "Record<string, number>", x: q => `Object.fromEntries([["a", ${q}], ["b", 3]])`, reads: [e => `${e}.a`, e => `Object.entries(${e}).length`], change: e => `${e}.z = 5;` },
  computed: { D: "Record<string, number>", x: q => `{ ["k" + ${q}]: ${q} }`, reads: [e => `Object.values(${e}).join()`], change: e => `${e}.z = 5;` },
  list: { D: "number[]", x: q => `[${q}, 4]`, reads: [e => `${e}.length`, e => `${e}.map(z => z + 1).join()`], change: e => `${e}.push(8);` },
  rows: { D: "{ n: number }[]", x: q => `[{ n: ${q} }]`, reads: [e => `${e}[0].n`, e => `${e}.map(z => z.n).join()`], change: e => `${e}.push({ n: 9 });` },
  rowsChosen: { D: "{ n: number; s?: string }[]", x: q => `(${q} > 1 ? [{ n: ${q} }] : [{ n: 0, s: "t" }])`, reads: [e => `${e}[0].n`, e => `${e}.map(z => z.n).join()`], change: e => `${e}[0].n += 1;`, typedChange: e => `${e}.push({ n: 9, s: "u" });` },
  tuple: { D: "[string, number]", x: q => `["k", ${q}]`, reads: [e => `${e}[1]`, e => `${e}.length`], change: e => `${e}[1] = 6;` },
  map: { D: "Map<string, number>", x: q => `new Map([["a", ${q}]])`, reads: [e => `${e}.get("a") ?? -1`, e => `${e}.size`], change: e => `${e}.set("z", 1);`, whole: e => `[...${e}]` },
  set: { D: "Set<number>", x: q => `new Set([${q}])`, reads: [e => `${e}.has(2)`], change: e => `${e}.add(7);`, whole: e => `[...${e}]` },
  caller: { D: "{ f: (z: number) => number }", x: q => `{ f: (z: number) => z + ${q} }`, reads: [e => `${e}.f(2)`], change: e => `${e}.f = z => z * 5;`, whole: e => `${e}.f(3)` },
  orNull: { D: "{ n: number | null }", x: q => `{ n: ${q} > 1 ? ${q} : null }`, reads: [e => `${e}.n ?? -1`], change: e => `${e}.n = null;` },
  either: { D: "{ v: string | number[] }", x: q => `{ v: ${q} > 1 ? [${q}] : "t" }`, reads: [e => `${e}.v.length`, e => `typeof ${e}.v`], change: e => `${e}.v = "u";` },
};

/** What holds the value: its type, the value, and the way back to what is inside. */
const holders = {
  plain: { T: D => D, x: x => x, at: e => e },
  member: { T: D => `{ d: ${D} }`, x: x => `{ d: ${x} }`, at: e => `${e}.d` },
  deep: { T: D => `{ id: number; o: { d: ${D} } }`, x: (x, q) => `{ id: ${q}, o: { d: ${x} } }`, at: e => `${e}.o.d` },
  item: { T: D => `(${D})[]`, x: x => `[${x}]`, at: e => `${e}[0]` },
  listed: { T: D => `{ l: (${D})[] }`, x: (x, q, again) => `{ l: [${again}, ${x}] }`, at: e => `${e}.l[1]` },
};

/** How it goes from where it is made to where it is read. T is the declared type or null. */
const routes = {
  returned: (T, x) => [`function make(q: number)${T ? `: ${T}` : ""} { return ${x("q")}; }\nconst o = make(2);`, "o"],
  arrow: (T, x) => [`const make = (q: number)${T ? `: ${T}` : ""} => (${x("q")});\nconst o = make(2);`, "o"],
  local: (T, x) => [`const make = (q: number) => { const v${T ? `: ${T}` : ""} = ${x("q")}; return v; };\nconst o = make(2);`, "o"],
  twoReturns: (T, x) => [`function make(q: number)${T ? `: ${T}` : ""} { if (q > 1) return ${x("q")}; return ${x("q")}; }\nconst o = make(2);`, "o"],
  receiver: (T, x) => [`const make = (q: number) => (${x("q")});\nconst o${T ? `: ${T}` : ""} = make(2);`, "o"],
  mapped: (T, x) => [`const l${T ? `: (${T})[]` : ""} = ns.map(q => (${x("q")}));`, "l[1]"],
  collected: (T, x) => [`const l${T ? `: (${T})[]` : ""} = [];\nfor (const q of ns) l.push(${x("q")});`, "l[1]"],
  assigned: (T, x) => [`let o${T ? `: ${T}` : ""} = ${x("ns[0]")};\nif (ns.length > 1) o = ${x("ns[1]")};`, "o"],
  method: (T, x) => [`class Maker { make(q: number)${T ? `: ${T}` : ""} { return ${x("q")}; } }\nconst o = new Maker().make(2);`, "o"],
  field: (T, x) => [`class Held { v${T ? `: ${T}` : ""} = ${x("ns[1]")}; }\nconst h = new Held();`, "h.v"],
  generic: (T, x) => [`const same = <A,>(a: A): A => a;\nconst o${T ? `: ${T}` : ""} = same(${x("ns[1]")});`, "o"],
  async: (T, x) => [`const make = async (q: number)${T ? `: Promise<${T}>` : ""} => (${x("q")});\nconst o = await make(2);`, "o"],
  found: (T, x) => [`const o = ns.map((q)${T ? `: ${T}` : ""} => (${x("q")})).find((z, k) => k === 1)!;`, "o"],
  sliced: (T, x) => [`const l${T ? `: (${T})[]` : ""} = [...ns, 3].map(q => (${x("q")})).slice(1, 2);`, "l[0]"],
  keyed: (T, x) => [`const m = new Map${T ? `<number, ${T}>` : ""}(ns.map(q => [q, ${x("q")}]${T ? "" : " as const"}));\nconst o = m.get(2)!;`, "o"],
  valued: (T, x) => [`const by${T ? `: Record<string, ${T}>` : ""} = { p: ${x("ns[1]")} };\nconst o = Object.values(by)[0];`, "o"],
  captured: (T, x) => [`const v${T ? `: ${T}` : ""} = ${x("ns[1]")};\nconst look = () => v;`, "look()"],
  yielded: (T, x) => [`function* make()${T ? `: Generator<${T}>` : ""} { for (const q of ns) yield ${x("q")}; }\nconst o = [...make()][1];`, "o"],
  passed: (T, x) => [`const pass = (v${T ? `: ${T}` : " = " + x("ns[0]")}) => v;\nconst o = pass(${x("ns[1]")});`, "o"],
};

/** Lists that begin empty: how they are filled with items x, and how they are then visited. */
const fills = {
  push: x => `for (const q of ns) l.push(${x("q")});`,
  pushTwo: x => `l.push(${x("ns[0]")});\nl.push(${x("ns[1]")});`,
  pushBoth: x => `l.push(${x("ns[0]")}, ${x("ns[1]")});`,
  unshift: x => `ns.forEach(q => { l.unshift(${x("q")}); });`,
  index: x => `l[0] = ${x("ns[0]")};\nl[1] = ${x("ns[1]")};`,
  loop: x => `for (let k = 0; k < 2; k++) { const made = ${x("ns[k]")}; l.push(made); }`,
  function: x => `const make = (q: number) => (${x("q")});\nl.push(make(1));\nl.push(make(2));`,
};
const visits = {
  map: (v, r) => `result.emit(l.map(x => ${r("x")}));`,
  indexed: (v, r) => `result.emit(l.map((x, k) => [k, ${r("x")}]));`,
  filter: (v, r) => `result.emit(l.filter((x, k) => k > 0).map(x => ${r("x")}));`,
  find: (v, r) => `const f = l.find((x, k) => k === 1);\nif (f !== undefined) result.emit(${r("f")});`,
  some: (v, r) => `result.emit([l.some(x => String(${r("x")}) === "2"), l.every(x => String(${r("x")}) !== "zz")]);`,
  sort: (v, r) => `l.sort((a, b) => String(${r("a")}).localeCompare(String(${r("b")})));\nresult.emit(${v.whole ? `l.map(x => ${v.whole("x")})` : "l"});`,
  reduce: (v, r) => `result.emit(l.reduce((a, x) => a + String(${r("x")}), ""));`,
  forEach: (v, r) => `l.forEach(x => { ${v.change("x")} });\nresult.emit(l.map(x => ${v.whole ? v.whole("x") : "x"}));`,
  forOf: (v, r) => `for (const x of l) result.emit(${r("x")});`,
  changed: (v, r) => `for (const x of l) { ${v.change("x")} }\nresult.emit(${v.whole ? v.whole("l[1]") : "l[1]"});`,
  flatMap: (v, r) => `result.emit(l.flatMap(x => [${r("x")}, 0]));`,
  named: (v, r) => `const show = (x: ${v.D}) => ${r("x")};\nresult.emit(l.map(show));`,
  spread: (v, r) => `const all = [...l, ...l];\nresult.emit(all.map(x => ${r("x")}));`,
  grouped: (v, r) => `const by = new Map<string, ${v.D}>();\nfor (const x of l) by.set(String(${r("x")}), x);\nresult.emit([...by.keys()]);`,
};

/** Kinds of value that one field can hold in turn: the arm of the union, two values, and a test for it. */
const kinds = {
  text: { D: "string", a: `"x"`, b: `"yy"` }, number: { D: "number", a: "1", b: "22" }, flag: { D: "boolean", a: "false", b: "true" },
  nothing: { D: "null", a: "null", b: "null" }, list: { D: "number[]", a: "[1]", b: "[2, 3]" }, texts: { D: "string[]", a: `["p"]`, b: `["q", "r"]` },
  record: { D: "{ a: number }", a: "{ a: 1 }", b: "{ a: 2 }" }, other: { D: "{ c: string; e?: number }", a: `{ c: "k" }`, b: `{ c: "m", e: 5 }` },
  pair: { D: "[string, number]", a: `["p", 1]`, b: `["q", 2]` }, rows: { D: "{ a: number }[]", a: "[{ a: 1 }]", b: "[{ a: 2 }, { a: 3 }]" },
  dictionary: { D: "Record<string, number>", a: "{ u: 1 }", b: "{ u: 1, w: 2 }" },
};
/** How the two kinds are told apart in v, or null where no ordinary test does it. */
function told(a, b) {
  const types = { text: "string", number: "number", flag: "boolean" }, lists = ["list", "texts", "pair", "rows"];
  const test = k => types[k] ? `typeof v === "${types[k]}"` : k === "nothing" ? "v === null" : lists.includes(k) ? "Array.isArray(v)" : null;
  const read = { text: "v.length", number: "v + 1", flag: "!v", nothing: `"none"`, list: "v.join()", texts: "v.join()", pair: "v[1]", rows: "v[0].a", record: "v.a", other: "v.c", dictionary: "Object.keys(v)" };
  const [s, t] = [test(a), test(b)];
  if (s === t || (s === null && t === null)) return null;
  return [{ test: s ?? `!(${t})`, read: read[a] }, { test: t ?? `!(${s})`, read: read[b] }];
}
/** The object whose field v changes, by where it is. */
const owners = {
  object: (D, x) => [`const o: { v: ${D} } = { v: ${x} };`, "o", `{ v: ${D} }`],
  inferred: (D, x) => [`const o = { v: ${x} as ${D} };`, "o", `{ v: ${D} }`],
  optional: (D, x) => [`const o: { v?: ${D} } = { v: ${x} };`, "o", `{ v?: ${D} }`],
  returned: (D, x) => [`function make(): { v: ${D} } { return { v: ${x} }; }\nconst o = make();`, "o", `{ v: ${D} }`],
  nested: (D, x) => [`const w: { id: number; o: { v: ${D} } } = { id: 1, o: { v: ${x} } };`, "w.o", `{ v: ${D} }`],
  item: (D, x) => [`const l: { v: ${D} }[] = [{ v: ${x} }];`, "l[0]", `{ v: ${D} }`],
  mapped: (D, x) => [`const l = ns.map((q): { q: number; v: ${D} } => ({ q, v: ${x} }));`, "l[1]", `{ v: ${D} }`],
  keyed: (D, x) => [`const m = new Map<string, { v: ${D} }>([["k", { v: ${x} }]]);\nconst o = m.get("k")!;`, "o", `{ v: ${D} }`],
  copied: (D, x) => [`const from: { v: ${D} } = { v: ${x} };\nconst o = { ...from, z: 1 };`, "o", `{ v: ${D} }`],
  instance: (D, x) => [`class Held { v: ${D} = ${x}; }\nconst o = new Held();`, "o", `{ v: ${D} }`],
};
const writers = {
  direct: (e, x) => `${e}.v = ${x};`,
  closure: (e, x) => `const change = (): void => { ${e}.v = ${x}; };\nchange();`,
  argument: (e, x, T) => `function change(h: ${T}): void { h.v = ${x}; }\nchange(${e});`,
  branch: (e, x) => `if (ns.length > 1) ${e}.v = ${x};`,
  loop: (e, x) => `for (const q of ns) if (q > 1) ${e}.v = ${x};`,
  callback: (e, x) => `ns.forEach(q => { if (q > 1) ${e}.v = ${x}; });`,
  local: (e, x, T, D) => `const next: ${D} = ${x};\n${e}.v = next;`,
};
const looks = {
  whole: e => `result.emit(${e});`,
  field: e => `const v = ${e}.v;\nresult.emit(v);`,
  tested: (e, D, [a, b]) => `const v = ${e}.v;\nif (${a.test}) result.emit(["first", ${a.read}]);\nelse if (${b.test}) result.emit(["second", ${b.read}]);`,
  passed: (e, D) => `const show = (v: ${D} | undefined): string => JSON.stringify(v) ?? "-";\nresult.emit(show(${e}.v));`,
};

/** Lists whose items a guard narrows: the item, the items, what the guard promises, the test, and what is then read. */
const narrowed = {
  member: { D: "{ a: number; b?: string }", items: `[{ a: 1 }, { a: 2, b: "t" }, { a: 3, b: undefined }]`, P: "{ a: number; b: string }", test: x => `${x}.b !== undefined`, read: x => `${x}.b.length + ${x}.a`, change: x => `${x}.b = "zz";` },
  nullMember: { D: "{ a: number; i: { n: number } | null }", items: `[{ a: 1, i: null }, { a: 2, i: { n: 4 } }]`, P: "{ a: number; i: { n: number } }", test: x => `${x}.i !== null`, read: x => `${x}.i.n + ${x}.a`, change: x => `${x}.i.n += 1;` },
  absent: { D: "{ n: number } | undefined", items: "[undefined, { n: 1 }, { n: 2 }]", P: "{ n: number }", test: x => `${x} !== undefined`, read: x => `${x}.n`, change: x => `${x}.n += 1;` },
  nullText: { D: "string | null", items: `["a", null, "bb"]`, P: "string", test: x => `${x} !== null`, read: x => `${x}.length`, change: () => "" },
  tagged: { D: `{ k: "a"; v: number } | { k: "b"; w: string }`, items: `[{ k: "a", v: 1 }, { k: "b", w: "q" }, { k: "a", v: 2 }]`, P: `{ k: "a"; v: number }`, test: x => `${x}.k === "a"`, read: x => `${x}.v + 1`, change: x => `${x}.v = 7;` },
  taggedOptional: { D: `{ k: "a"; v?: number } | { k: "b"; w: string }`, items: `[{ k: "a" }, { k: "b", w: "q" }, { k: "a", v: 2 }]`, P: `{ k: "a"; v: number }`, test: x => `${x}.k === "a" && ${x}.v !== undefined`, read: x => `${x}.v + 1`, change: x => `${x}.v = 7;` },
  mixed: { D: "string | number", items: `["a", 1, "b", 2]`, P: "number", test: x => `typeof ${x} === "number"`, read: x => `${x} * 2`, change: () => "" },
  listOr: { D: "string | string[]", items: `["a", ["b", "c"], "d"]`, P: "string[]", test: x => `Array.isArray(${x})`, read: x => `${x}.join("+")`, change: x => `${x}.push("z");` },
  instance: { D: "Cat | Dog", before: "class Cat { lives = 9; }\nclass Dog { name = \"rex\"; }\n", items: "[new Cat(), new Dog()]", P: "Dog", test: x => `${x} instanceof Dog`, read: x => `${x}.name`, change: x => `${x}.name = "max";` },
};
const guards = {
  function: (g, n) => [`function ok(x: ${g.D}): x is ${g.P} { return ${g.test("x")}; }\n`, "ok"],
  arrow: (g, n) => [`const ok = (x: ${g.D}): x is ${g.P} => ${g.test("x")};\n`, "ok"],
  wrapped: (g, n) => [`const ok = (x: ${g.D}): x is ${g.P} => ${g.test("x")};\n`, "x => ok(x)"],
  inline: (g, n) => ["", `(x): x is ${g.P} => ${g.test("x")}`],
  inferred: (g, n) => ["", `x => ${g.test("x")}`],
};
const uses = {
  map: (g, ok) => `result.emit(l.filter(${ok}).map(x => ${g.read("x")}));`,
  kept: (g, ok) => `const kept = l.filter(${ok});\nresult.emit(kept);\nresult.emit(${g.read("kept[0]")});`,
  typed: (g, ok) => `const kept: (${g.P})[] = l.filter(${ok});\nfor (const x of kept) result.emit(${g.read("x")});`,
  wide: (g, ok) => `const kept: (${g.D})[] = l.filter(${ok});\nresult.emit(kept.length);\nresult.emit(kept);`,
  changed: (g, ok) => `for (const x of l.filter(${ok})) { ${g.change("x")} }\nresult.emit(l.length);\nresult.emit(l.filter(${ok}));`,
  find: (g, ok) => `const x = l.find(${ok});\nif (x !== undefined) result.emit(${g.read("x")});`,
  last: (g, ok) => `const x = l.findLast(${ok});\nresult.emit(x === undefined ? "none" : ${g.read("x")});`,
  counted: (g, ok) => `result.emit([l.some(${ok}), l.every(${ok}), l.findIndex(${ok})]);`,
  copied: (g, ok) => `result.emit([...l.filter(${ok}), ...l.filter(${ok})].map(x => ${g.read("x")}));`,
  given: (g, ok) => `const count = (xs: readonly (${g.P})[]): number => xs.length;\nresult.emit(count(l.filter(${ok})));`,
  returned: (g, ok) => `const pick = (xs: (${g.D})[]) => xs.filter(${ok});\nresult.emit(pick(l).map(x => ${g.read("x")}));`,
};

export async function everyday() {
  const set = new Programs();
  let turn = 0;
  // Each program stands in the next place, so that every combination meets many of them.
  const add = (id, body, before = "") => {
    const [name, place] = places[turn++ % places.length];
    const lines = body.split("\n"), classes = lines.filter(line => line.startsWith("class ")), rest = lines.filter(line => !line.startsWith("class "));
    return set.addOrSkip(`${id}|${name}`, START + before + classes.map(line => line + "\n").join("") + place(rest.join("\n")));
  };

  for (const [v, value] of Object.entries(values)) for (const [h, holder] of Object.entries(holders)) for (const [r, route] of Object.entries(routes)) for (const typed of [false, true]) {
    const x = q => holder.x(value.x(q), q, value.x("ns[0]"));
    const [made, e] = route(typed ? holder.T(value.D) : null, x);
    const at = holder.at(e), whole = value.whole ? value.whole(at) : e;
    const reads = [...value.reads, ...(typed ? value.typed ?? [] : [])].map(read => `result.emit(${read(at)});`).join("\n");
    const change = typed && value.typedChange ? value.typedChange(at) : value.change(at);
    const id = `flow/${v}|${h}|${r}|${typed ? "typed" : "free"}`;
    if (turn % 2 === 0) await add(`${id}|read`, `${made}\n${reads}\nresult.emit(${whole});`);
    else await add(`${id}|change`, `${made}\n${change}\nresult.emit(${whole});\n${reads}`);
  }

  for (const [v, value] of Object.entries(values)) for (const [f, fill] of Object.entries(fills)) for (const [n, visit] of Object.entries(visits)) for (const deep of [false, true]) {
    const x = q => deep ? `{ d: ${value.x(q)} }` : value.x(q);
    const inner = deep ? { D: `{ d: ${value.D} }`, change: e => value.change(`${e}.d`), whole: value.whole && (e => value.whole(`${e}.d`)) } : value;
    const read = value.reads[turn % value.reads.length];
    await add(`growing/${v}|${f}|${n}|${deep ? "deep" : "plain"}`, `const l = [];\n${fill(x)}\n${visit(inner, e => read(deep ? `${e}.d` : e))}`);
  }

  for (const [a, first] of Object.entries(kinds)) for (const [b, second] of Object.entries(kinds)) {
    if (a === b) continue;
    const D = `${first.D} | ${second.D}`, tests = told(a, b);
    for (const [o, owner] of Object.entries(owners)) for (const [w, writer] of Object.entries(writers)) {
      const [look, show] = tests ? Object.entries(looks)[turn % 4] : Object.entries(looks)[[0, 1, 3][turn % 3]];
      const [made, e, T] = owner(D, first.a);
      await add(`changes/${a}|${b}|${o}|${w}|${look}`, `${made}\n${writer(e, second.b, T, D)}\n${show(e, D, tests)}`);
    }
  }

  for (const [g, item] of Object.entries(narrowed)) for (const [f, guard] of Object.entries(guards)) for (const [u, use] of Object.entries(uses)) for (const from of ["declared", "returned", "member"]) {
    const [before, ok] = guard(item);
    const list = from === "declared" ? `const l: (${item.D})[] = ${item.items};` : from === "returned" ? `const make = (): (${item.D})[] => ${item.items};\nconst l = make();` : `const w: { l: (${item.D})[] } = { l: ${item.items} };\nconst { l } = w;`;
    await add(`guards/${g}|${f}|${u}|${from}`, `${list}\n${use(item, ok)}`, (item.before ?? "") + before);
  }
  return set.list;
}
