// One source for each rule no corpus source entered at the end of phase 1 (coverage
// report, section 8), then the operand table those rules share with `for (x in y)`.

// A class's base is a left-hand-side expression: an index, a `!` and a template apply to it.
class C1 extends bases[0] {}
class C2 extends Base! {}
class C3 extends factory`x` {}
// After a base's arguments, where the plain reading continues.
class C4 extends mixin(A)! {}
class C5 extends a.b[c]!.d<T> {}
class C6 extends factory<U>(1) {}

// The operand of `<T>x` is a unary expression: a template and a generic call apply to it,
// and the assertion ends before a binary operator.
const x1 = <T>factory`x`;
const x2 = <T>factory<U>();
const x3 = <T>factory<U>`x`;
const x4 = <T>a[0]!.b`t` + 1;
const x5 = <T>a.b in c;

// The head of `for (x in y)` reads the same operand and stops before `in`.
for (a.b in y) {}
for (a[0] in y) {}
for (f`x` in y) {}
for (f<U>() in y) {}
for (a! in y) {}
for (x in y in z) {}
for (a.b in c in d) {}
