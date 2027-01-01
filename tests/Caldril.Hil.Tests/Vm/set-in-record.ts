// spec: TS-COLLECTION-002(3)
type Box<T> = { readonly value: T };
function box<T>(value: T): Box<T> { return { value }; }
function open<T, U>(b: Box<T>, f: (v: T) => U): U { return f(b.value); }
function make<A>(a: A): Box<Set<A>> { return box(new Set<A>().add(a)); }
console.log(open(make(1), s => s.has(1)));
// > true
