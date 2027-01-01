// spec: VM-LOAD-016(4)
interface I { get(): number }
class C { get(): number { return 1; } }
class D extends C { override get(): number { return 2; } }
const d: C = new D();
const absent: C | undefined = undefined;
console.log((d as I).get(), (d as I | undefined)!.get(), (absent as I | undefined) === undefined);
// > 2 2 true
interface Pair { x: number; y?: string }
function match(p: Pair) { console.log(p.x, p.y); }
match({x: 3});
match({x: 4, y: "b"});
// > 3 undefined
// > 4 b

interface Result<T> { read(): T; }
function reader<T>(obj: Result<T>): () => T { return obj.read; }
const obj = { read() { return 42; } };
const first = reader<number>(obj);
const second = reader<number>(obj);
console.log(first === second, first());
// > true 42
