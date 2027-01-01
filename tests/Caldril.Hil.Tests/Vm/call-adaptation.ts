// spec: VM-EXEC-017(6)
function consume(x: number | string) { return typeof x === "number" ? x + 1 : 0; }
const alias: (x: number) => number = consume;
console.log(consume === alias, alias(6));
function value() { return -3; }
const wider: () => number | string = value;
console.log(value === wider, wider());
function join(left: number, right: number) { return left + right; }
const pair: [number, number] = [1, 2];
console.log(join(...pair));
// > true 7
// > true -3
// > 3
function identity<T>(value: T): T { return value; }
const numeric: (x: number) => number = identity;
const text: (x: string) => string = identity;
console.log(identity === numeric, identity === text, numeric(-0), text("abc"));
// > true true -0 abc

console.log([2, 3].map(consume).join());
// > 3,4
let count = 0;
const defaults = (x: number | null = ++count) => x;
const invoke = defaults;
console.log(invoke(), invoke(null), invoke(), count);
// > 1 null 2 2

function take(first: number, ...xs: number[]) {
    xs[0] = 99;
    return first + xs.length;
}
const source = [4, 5];
const takeAlias = take;
console.log(takeAlias(1, ...source), take(2, ...source, 6), source[0]);
// > 3 5 4
