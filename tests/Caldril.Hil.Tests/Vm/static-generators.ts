// spec: TS-STATIC-015(9), TS-ASSIGN-024(57)
class Root {
    static n = 0;
    static *items() { yield this.n; }
}
class One extends Root { static override n = 1; }
class Two extends Root { static override n = 2; }
console.log(One.items().next().value, Two.items().next().value);
// > 1 2
function list<T extends object>(x: T) { return Object.keys(x).join(); }
const m: Record<string, number[]> = { z: [1], 4: [], a: [2] };
console.log(list(m), list({ a: 1 }), list([1, 2]));
// > 4,z,a a 0,1
export {};
