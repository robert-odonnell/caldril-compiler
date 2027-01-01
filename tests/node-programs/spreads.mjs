// Spreads in object literals: operands, positions in the literal, places the literal stands in, and member types.
import { Programs } from "./node.mjs";

/** Every operand by position, by place and by member type; the other two rotate. */
export function broad() {
const set = new Programs();
// name, type, before, override, how it is shown, optional
const types = [
  ["number","number","1","5",o=>`${o}.b`],
  ["boolean","boolean","true","false",o=>`${o}.b`],
  ["boolean2","boolean","true","true",o=>`${o}.b`],
  ["string","string",'"q"','"r"',o=>`${o}.b`],
  ["array","number[]","[1, 2]","[5]",o=>`${o}.b`],
  ["object","{ n: number }","{ n: 1 }","{ n: 5 }",o=>`${o}.b.n`],
  ["nullable","number | null","1","null",o=>`${o}.b`],
  ["union",'"x" | "y"','"x"','"y"',o=>`${o}.b`],
  ["numOrStr","number | string","1",'"r"',o=>`${o}.b`],
  ["function","() => number","() => 1","() => 5",o=>`${o}.b()`],
  ["optnumber","number","1","5",o=>`${o}.b ?? "none"`,true],
  ["optstring","string",'"q"','"r"',o=>`${o}.b ?? "none"`,true],
];
const ops = {
  condLitEmpty: v=>`(c ? { b: ${v} } : {})`,
  condEmptyLit: v=>`(c ? {} : { b: ${v} })`,
  condLitOther: v=>`(c ? { b: ${v} } : { a: 7 })`,
  condBothB: v=>`(c ? { b: ${v}, a: 7 } : { b: ${v} })`,
  condLitWide: v=>`(c ? { b: ${v}, a: 7 } : { a: 8 })`,
  condAEmpty: v=>`(c ? { a: 7 } : {})`,
  condLitUndef: v=>`(c ? { b: ${v} } : undefined)`,
  condLitNull: v=>`(c ? { b: ${v} } : null)`,
  condVarUndef: v=>`(c ? eb : undefined)`,
  condVarEmpty: v=>`(c ? eb : {})`,
  condEmptyVar: v=>`(c ? {} : eb)`,
  condVarVar: v=>`(c ? eb : z)`,
  condVarLit: v=>`(c ? eb : { a: 7 })`,
  condSpreadEmpty: v=>`(c ? { ...y } : {})`,
  condSpreadUndef: v=>`(c ? { ...y, a: 3 } : undefined)`,
  condNested: v=>`(c ? { b: ${v} } : d ? { a: 6 } : {})`,
  condNested2: v=>`(c ? { b: ${v} } : d ? { a: 6 } : undefined)`,
  andLit: v=>`(c && { b: ${v} })`,
  litSpreadY: v=>`{ ...y }`,
  litSpreadZ: v=>`{ ...z }`,
  litSpreadEb: v=>`{ ...eb }`,
  litDeep: v=>`{ ...{ ...y } }`,
  litSpreadCond: v=>`{ ...(c ? { b: ${v} } : {}) }`,
  litSpreadPlus: v=>`{ ...y, a: 3 }`,
  litPlusSpread: v=>`{ a: 3, ...y }`,
  computedA: v=>`{ ["a"]: 5 }`,
  computedB: v=>`{ ["b"]: ${v} }`,
  computedVar: v=>`{ [ka]: 5 }`,
  lone: v=>`{ b: ${v} }`,
  loneA: v=>`{ a: 7 }`,
  loneEmpty: v=>`{}`,
  loneQuoted: v=>`{ "b": ${v} }`,
  loneShort: v=>`{ b }`,
  variable: v=>`y`,
  variableEb: v=>`eb`,
  variableOpt: v=>`yo`,
  nullishEmpty: v=>`(yo ?? {})`,
  nullishLit: v=>`(yo ?? { b: ${v} })`,
  nullishLitA: v=>`(yo ?? { a: 7 })`,
  nullishVar: v=>`(yo ?? z)`,
  orVar: v=>`(yo || z)`,
  call: v=>`f()`,
  callNullish: v=>`(fo() ?? {})`,
  callOpt: v=>`fo()`,
  comma: v=>`(n++, { a: 2 })`,
  commaB: v=>`(n++, { b: ${v} })`,
  asOpt: v=>`({ ...y } as Y)`,
  asLit: v=>`({ b: ${v} } as Y)`,
  satisfies: v=>`({ a: 7 } satisfies Y)`,
  parens: v=>`(((c ? ({ b: ${v} }) : ({}))))`,
  iife: v=>`((): Y => ({ ...y }))()`,
  iifeInf: v=>`(() => ({ a: 7 }))()`,
  member: v=>`w.y`,
  memberOpt: v=>`wo?.y`,
  element: v=>`ys[0]`,
  litUndefA: v=>`{ a: undefined }`,
  annotated: v=>`{ ...y, ...z }`,
};
const positions = {
  after: (b,s)=>`{ k: "K", b: ${b}, ...${s} }`,
  first: (b,s)=>`{ ...${s}, k: "K", b: ${b} }`,
  between: (b,s)=>`{ k: "K", b: ${b}, ...${s}, a: 3 }`,
  afterA: (b,s)=>`{ a: 3, k: "K", b: ${b}, ...${s} }`,
  afterVar: (b,s)=>`{ ...t0, ...${s} }`,
  afterVarAndMember: (b,s)=>`{ ...t0, b: ${b}, ...${s} }`,
  twice: (b,s)=>`{ k: "K", b: ${b}, ...${s}, ...(d ? { a: 9 } : {}) }`,
  twiceBefore: (b,s)=>`{ k: "K", b: ${b}, ...(d ? { a: 9 } : {}), ...${s} }`,
  afterZ: (b,s)=>`{ k: "K", b: ${b}, ...z, ...${s} }`,
};
const places = {
  declared: l=>[`const o: T = ${l};`,"o"],
  argument: l=>[`function g(t: T): T { return t; }\nconst o = g(${l});`,"o"],
  returned: l=>[`function g(): T { return ${l}; }\nconst o = g();`,"o"],
  arrow: l=>[`const g = (): T => (${l});\nconst o = g();`,"o"],
  element: l=>[`const l: T[] = [${l}];`,"l[0]"],
  callback: l=>[`const l = ns.map((q): T => (${l}));`,"l[1]"],
  callbackCtx: l=>[`const l: T[] = ns.map(q => (${l}));`,"l[1]"],
  callbackNoType: l=>[`const l = ns.map(q => (${l}));`,"l[1]"],
  field: l=>[`class K { t: T = ${l}; }\nconst o = new K();`,"o.t"],
  cast: l=>[`const o = ${l} as T;`,"o"],
  satisfies: l=>[`const o = ${l} satisfies T;`,"o"],
  untyped: l=>[`const o = ${l};`,"o"],
  member: l=>[`const o: { t: T } = { t: ${l} };`,"o.t"],
  assigned: l=>[`let o: T = t0;\no = ${l};`,"o"],
  pushed: l=>[`const l: T[] = [];\nl.push(${l});`,"l[0]"],
  defaulted: l=>[`function g(t: T = ${l}): T { return t; }\nconst o = g();`,"o"],
  record: l=>[`const r: Record<string, T> = { x: ${l} };\nconst o = r["x"];`,"o"],
  mapped: l=>[`const m = new Map<string, T>();\nm.set("x", ${l});\nconst o = m.get("x")!;`,"o"],
  ternary: l=>[`const o: T = ns.length > 1 ? ${l} : t0;`,"o"],
  readonly: l=>[`const o: Readonly<T> = ${l};`,"o"],
  iface: l=>[`interface I { a?: number; k: string; b: B }\nconst o: I = ${l};`,"o"],
  generic: l=>[`function id<X>(x: X): X { return x; }\nconst o = id<T>(${l});`,"o"],
};
function prog(ty,op,pos,pl,c,d){
  const [,B,v1,v2,show,opt]=ty; const q=opt?"?":"";
  const pre=[
   `const ns: number[] = [1, 2];`,`type B = ${B};`,`type T = { a?: number; k: string; b${q}: B };`,`type Y = { a?: number; b?: B };`,
   `const c = ns.length > ${c?1:9};`,`const d = ns.length > ${d?1:9};`,`let n = 0;`];
  const l=positions[pos](v1,ops[op](v2)); const body=places[pl](l); const text=l+body[0];
  const add=(re,s)=>{ if(re.test(l)||re.test(pre.join())) if(re.test(l)) pre.push(s); };
  if (/\by\b|yo|w\.|wo|ys|f\(\)|fo\(\)/.test(l)) pre.push(`const y: Y = c ? { b: ${v2} } : {};`);
  add(/\bz\b/,`const z: { a?: number } = ${d?"{ a: 4 }":"{}"};`);
  add(/\beb\b/,`const eb: { b: B } = { b: ${v2} };`);
  add(/\{ b \}/,`const b: B = ${v2};`);
  add(/\byo\b/,`const yo: Y | undefined = c ? y : undefined;`);
  add(/\bf\(\)/,`function f(): Y { return y; }`);
  add(/\bfo\(\)/,`function fo(): Y | undefined { return c ? y : undefined; }`);
  add(/\bw\./,`const w: { y: Y } = { y };`);
  add(/\bwo\b/,`const wo: { y: Y } | undefined = c ? { y } : undefined;`);
  add(/\bys\b/,`const ys: Y[] = [y];`);
  add(/\bka\b/,`const ka = "a";`);
  if (/\bt0\b/.test(text)) pre.push(`const t0: T = { k: "K0", b: ${v1} };`);
  return [...pre,body[0],`result.emit(${body[1]}.k);`,`result.emit(${show(body[1])});`,`result.emit(${body[1]}.a ?? -1);`,`result.emit(n);`].join("\n")+"\n";
}
function push(t,op,pos,pl,c,d){
  set.add(`${op}|${pos}|${pl}|${types[t][0]}|${c?1:0}${d?1:0}`, prog(types[t],op,pos,pl,c,d));
}
const O=Object.keys(ops),P=Object.keys(positions),L=Object.keys(places);
const okL=L.filter(x=>x!=="untyped"&&x!=="callbackNoType"&&x!=="satisfies");
let i=0;
// every operand x position x both conditions, places and types rotating
for(const op of O)for(const pos of P)for(const c of [0,1]){push(i%types.length,op,pos,okL[(i*7)%okL.length],c,(i>>1)&1);i++;}
// every operand x place, not taken and taken, number/rotating type
for(const op of O)for(const pl of L)for(const c of [0,1]){push(c?i%types.length:0,op,c?P[i%P.length]:"after",pl,c,0);i++;}
// every operand x member type, declared
for(const op of O)for(let t=0;t<types.length;t++)for(const c of [0,1])push(t,op,"after","declared",c,0);
return set.list;
}

/** A null that overrides through an operand that may be absent, and an operand whose type names fewer members than its value has. */
export function targeted() {
const set = new Programs(), add = (id, src) => set.add(id, src);
const H=c=>`const ns: number[] = [1, 2];\nconst c = ns.length > ${c?1:9};\n`;
const B=[["num|null","number | null","1",["null","5"]],["str|null","string | null",'"q"',["null",'"r"']],["bool|null","boolean | null","true",["null","false"]],["obj|null","{ n: number } | null","{ n: 1 }",["null","{ n: 5 }"]],["arr|null","number[] | null","[1]",["null","[5]"]],["num","number","1",["5"]],["str","string",'"q"',['"r"']],["bool","boolean","true",["false"]]];
const nul={
 condVarUndef:["(c ? eb : undefined)"], undefCondVar:["(c ? undefined : eb)"], condVarNull:["(c ? eb : null)"], condLitUndef:v=>[`(c ? { b: ${v} } : undefined)`], condLitEmpty:v=>[`(c ? { b: ${v} } : {})`],
 var:["eb"], optVar:["eu"], optVarNull:["en"], optVarBang:["eu!"], callOpt:["fu()"], call:["fe()"], memberOpt:["wo?.e"], litOfOpt:["{ ...eu }"], litOfCond:["{ ...(c ? eb : undefined) }"], vopt:["yb"], voptUndef:["(c ? yb : undefined)"], optVopt:["yu"], nullish:["(eu ?? eb)"], narrowed:["(eu !== undefined ? eu : undefined)"], annotatedVar:["cv"], elem:["es.at(0)"], mapGet:['mp.get("x")'], find:["es.find(e => c)"],
};
for(const [bn,bt,v1,v2s] of B)for(const v2 of v2s)for(const c of [1,0])for(const [n,f] of Object.entries(nul))for(const bopt of ["","?"])for(const [pn,p] of [["after",s=>`{ b: ${v1}, ...${s} }`],["afterVar",s=>`{ ...t0, ...${s} }`],["more",s=>`{ k: 1, b: ${v1}, ...${s}, a: 3 }`]]){
 const op=(typeof f==="function"?f(v2):f)[0];
 const show=bn==="obj|null"?`o.b?.n ?? "nul"`:`o.b ?? "nul"`;
 const pre={eb:`const eb: { b: B } = { b: ${v2} };`,eu:`const eu: { b: B } | undefined = c ? { b: ${v2} } : undefined;`,en:`const en: { b: B } | null = c ? { b: ${v2} } : null;`,"fu\\(":`function fu(): { b: B } | undefined { return c ? { b: ${v2} } : undefined; }`,"fe\\(":`function fe(): { b: B } { return { b: ${v2} }; }`,wo:`const wo: { e: { b: B } } | undefined = c ? { e: { b: ${v2} } } : undefined;`,yb:`const yb: { b?: B } = c ? { b: ${v2} } : {};`,yu:`const yu: { b?: B } | undefined = c ? { b: ${v2} } : undefined;`,cv:`const eb: { b: B } = { b: ${v2} };\nconst cv: { b: B } | undefined = c ? eb : undefined;`,es:`const es: { b: B }[] = c ? [{ b: ${v2} }] : [];`,mp:`const mp = new Map<string, { b: B }>();\nif (c) mp.set("x", { b: ${v2} });`,t0:`const t0: T = { b: ${v1} };`};
 if(n==="optVarBang"&&!c)continue;
 const l=p(op);
 add(`null:${n}|${pn}|${bn}${bopt}=${v2}|${c}`,H(c)+`type B = ${bt};\ntype T = { a?: number; k?: number; b${bopt}: B };\n`+Object.entries(pre).filter(([k])=>new RegExp("\\b"+k).test(l)).map(x=>x[1]).join("\n")+`\nconst o: T = ${l};\nresult.emit(${show});\nresult.emit(o.a ?? -1);\n`);
}
// width: the operand's static type is narrower than the value
const wide={
 nullishReduced:[`const y: Y = { b: 5 };\nconst yo: Y | undefined = c ? y : undefined;\nconst z: Z = {};`,"(yo ?? z)"],
 nullishReducedLitVar:[`const y: Y = { b: 5 };\nconst yo: Y | undefined = c ? y : undefined;\nconst z: Z = { a: 4 };\nconst v = yo ?? z;`,"v"],
 condReduced:[`const y: Y = { b: 5 };\nconst z: Z = {};`,"(c ? y : z)"],
 condReducedVar:[`const y: Y = { b: 5 };\nconst z: Z = {};\nconst v = c ? y : z;`,"v"],
 arrayReduced:[`const y: Y = { b: 5 };\nconst z: Z = {};\nconst v = [y, z];`,"v[0]"],
 widenedVar:[`const y: Y = { b: 5 };\nconst z: Z = y;`,"z"],
 widenedReq:[`const y = { a: 7, b: 5 };\nconst z: { a: number } = y;`,"z"],
 widenedParam:[`const y = { a: 7, b: 5 };\nfunction h(z: { a: number }): T { return { b: 1, ...z }; }`,null,"h(y)"],
 widenedAs:[`const y: Y = { b: 5 };`,"(y as Z)"],
 widenedReturn:[`const y: Y = { b: 5 };\nfunction h(): Z { return y; }`,"h()"],
 iface:[`interface P { a: number }\ninterface Q extends P { b: number }\nconst q: Q = { a: 7, b: 5 };\nconst z: P = q;`,"z"],
 rest:[`const y = { a: 7, b: 5 };\nconst { b, ...r } = y;`,"r"],
};
for(const [n,[pre,op,expr]] of Object.entries(wide))for(const c of [1,0])for(const [pn,p] of [["after",s=>`{ b: 1, ...${s} }`],["afterVar",s=>`{ ...t0, ...${s} }`],["more",s=>`{ k: 1, b: 1, ...${s}, a: 3 }`]])
 add(`wide:${n}|${pn}|num|${c}`,H(c)+`type T = { a?: number; k?: number; b: number };\ntype Y = { a?: number; b?: number };\ntype Z = { a?: number };\nconst t0: T = { b: 1 };\n${pre}\nconst o: T = ${expr??p(op)};\nresult.emit(o.b);\nresult.emit(o.a ?? -1);\n`);
return set.list;
}

/** Other ways to write such a spread, and forms that Caldril once refused. */
export function rewrites() {
const set = new Programs();
const F={
 varOptFromVar:[`const v: { b?: B } = c ? eb : {};`,`v`],
 varUndefFromVar:[`const v: { b?: B } | undefined = c ? eb : undefined;`,`v`],
 varUndefReq:[`const v: { b: B } | undefined = c ? eb : undefined;`,`v`],
 varInferred:[`const v = c ? eb : undefined;`,`v`],
 copyUndef:[``,`(c ? { ...eb } : undefined)`],
 copyEmpty:[``,`(c ? { ...eb } : {})`],
 fieldEmpty:[``,`(c ? { b: eb.b } : {})`],
 fieldUndef:[``,`(c ? { b: eb.b } : undefined)`],
 lonePlain:[``,`eu`],
 optFromOpt:[`const v: { b?: B } = eu ?? {};`,`v`],
 nested:[``,`(c ? { b: eb.b } : d ? { a: 6 } : {})`],
 nestedVar:[`const v: { a?: number; b?: B } = c ? { b: eb.b } : d ? { a: 6 } : {};`,`v`],
 nestedVar2:[`const v: { a?: number; b?: B } = c ? eb : d ? { a: 6 } : {};`,`v`],
 nullishEmpty:[``,`(eu ?? {})`],
 callEmpty:[`function fu(): { b: B } | undefined { return eu; }`,`(fu() ?? {})`],
 yoZ:[`const y: { a?: number; b?: B } = c ? { b: eb.b } : {};\nconst yo: { a?: number; b?: B } | undefined = c ? y : undefined;\nconst z: { a?: number } = {};\nconst v: { a?: number; b?: B } = yo ?? z;`,`v`],
 yoZsplit:[`const y: { a?: number; b?: B } = c ? { b: eb.b } : {};\nconst yo: { a?: number; b?: B } | undefined = c ? y : undefined;\nconst z: { a?: number; b?: B } = {};`,`(yo ?? z)`],
 condSame:[`const y: { a?: number; b?: B } = { b: eb.b };\nconst z: { a?: number; b?: B } = {};`,`(c ? y : z)`],
 twoMember:[`const e2: { a: number; b: B } = { a: 9, b: eb.b };`,`(c ? e2 : undefined)`],
 knInferred:[`const e3 = { b: eb.b };`,`(c ? e3 : undefined)`],
 noBefore:[``,`(c ? eb : undefined)`,s=>`{ a: 1, ...${s} }`],
 thenAfter:[``,`(c ? eb : undefined)`,s=>`{ ...${s}, b: 1 }`],
};
for(const [B,v1,v2] of [["number","1","5"],["number | null","1","5"],["number | null","1","null"],["string | null",'"q"',"null"]])for(const c of [1,0])for(const d of [1,0])for(const [n,[pre,op,p]] of Object.entries(F)){
 const src=`const ns: number[] = [1, 2];\nconst c = ns.length > ${c?1:9};\nconst d = ns.length > ${d?1:9};\ntype B = ${B};\ntype T = { a?: number; b${n==="noBefore"?"?":""}: B };\nconst eb: { b: B } = { b: ${v2} };\nconst eu: { b: B } | undefined = c ? eb : undefined;\n${pre}\nconst o: T = ${(p??(s=>`{ b: ${v1}, ...${s} }`))(op)};\nresult.emit(o.b ?? "nul");\nresult.emit(o.a ?? -1);\n`;
 set.add(`${n}|${B.replace("|","/")}=${v2}|${c}${d}`,src);
}

return set.list;
}
