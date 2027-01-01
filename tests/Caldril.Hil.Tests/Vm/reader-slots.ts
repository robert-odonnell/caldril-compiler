// spec: TS-PATTERN-006(26), TS-PATTERN-006(27)
interface Reader<T> { read(): T }
function getValue<T>(r: Reader<T>): T { return r.read(); }
function constant<T>(x: T): Reader<T> { return { read() { return x; } }; }
const names: Reader<string[]> = { read() { return ["first", "second"]; } };
console.log(getValue(constant(42)), getValue(names).join());
// > 42 first,second
