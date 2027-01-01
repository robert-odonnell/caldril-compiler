// An arrow function is a whole assignment expression (ledger R-07): nothing applies to it.
// Each case is followed by what TypeScript reads as the next statement.

const f1 = () => {}
(anotherFunction)()
const f2 = () => {}
[1, 2].forEach(g)
const f3 = async () => {}
`t`
const f4 = <T,>(x: T) => {}
(b)
const f5 = () => () => {}
(b)
const f6 = c ? () => {} : () => {}
(b)
a = b = () => {}
(c)
x = () => {}
y = () => {}
const f7 = () => {}
++x
const f8 = () => {}
!x
const f9 = x => {}
<T>y
z = () => {}
- 1
const f10 = () => {};
(b)
class A1 { #m = 1; static x = () => {}
[k] = 1 }
export default () => {}
(b)

// In parentheses it is an ordinary operand, and other operands keep their suffixes.
const k1 = (() => {})();
const k2 = (async () => {})().then;
const k3 = a || (() => {}) || b;
const k4 = (() => {})?.name;
const k5 = (() => {}) ? 1 : 2;
f(() => {}, 1)(2); [() => {}][0]; ({ a: () => {} }).a();
const k6 = function () {}
(b)

// An expression body reads to its end, so the call belongs to the body.
const e1 = () => a
(b)
const e2 = () => ({})
(b)

// What follows the arrow function inside an enclosing construct is that construct's.
const o1 = { m: () => {}
, n: 1 }; g(a => {}
)
const t1 = true ? () => {} : 1
const d1 = () => {}, d2 = 2
for (const f = () => {}; ;) {}
for (a of [() => {}]) {}
