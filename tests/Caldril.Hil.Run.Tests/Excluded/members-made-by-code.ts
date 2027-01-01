// excludes: members made by code
export {};
const o: any = {}; let reads = 0; Object.defineProperty(o, "size", { get: () => ++reads, enumerable: true }); console.log(o.size, o.size);
const seen: string[] = [], p = new Proxy({ a: 1 } as any, { get: (t, k) => { seen.push(String(k)); return t[k]; } }); console.log(p.a, p.b, seen.join());
// > 1 2
// > 1 undefined a,b
