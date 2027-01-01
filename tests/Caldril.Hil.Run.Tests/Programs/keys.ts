// A number written as a key is the text it is worth, and so is one that a type or a constant says (PropertyDefinitionEvaluation).
const C: any = class { [1_2_3]() { return 1; } static [1_2_3]() { return 2; } get [.5]() { return 3; } [1e55]() { return 4; } "a b"() { return 5; } "[x]"() { return 6; } };
const c = new C(); console.log(c[1_2_3](), C[123](), c[.5], c[1e55](), c["a b"](), c["[x]"](), c[`a b`]());
const K = "g"; class D { get [K]() { return 1; } [K + 1]() { return 2; } 7() { return 3; } } const d: any = new D(), e = new D(); console.log(d[K], d.g, e[K], d[K + 1](), e[7]());
// Inside a class its name is the class, whatever the variable outside is given (ClassDefinitionEvaluation).
let E: any = class Inner { m() { return Inner; } set() { (Inner as any) = 1; } }; const kept = E; try { new E().set(); } catch (x: any) { console.log(x.name); } E = 2; console.log(new kept().m() === kept);
// There is no object: that throws before the key is made a text, for a read and for a write (GetValue, PutValue).
const t = (f: () => any) => { try { return f(); } catch (x: any) { return x.name; } }; const k: any = { toString() { throw new RangeError(); } }, none: any = null;
console.log(t(() => none[k]), t(() => { none[k] = 1; }), t(() => { none[k] += 1; }), t(() => c[k]));
const gone: any = { a: 1, b: 2, c: 3 }; delete (gone.a as any); delete gone.b!; console.log(Object.keys(gone).join());
console.log(t(() => ({ m() { delete (super.toString as any); } }).m()), t(() => (undefined as any)()), t(() => (globalThis as any)()));
// > 1 2 3 4 5 6 5
// > 1 1 1 2 3
// > TypeError
// > true
// > TypeError TypeError TypeError RangeError
// > c
// > ReferenceError TypeError TypeError
