// A suffix binds only to an operand as tight as itself (ledger R-11): after a cast or a
// postfix operator, a line that starts with `(`, `[` or a template is the next statement.
const a1 = b as Foo
(c as Bar).baz()
const a2 = b as Foo
[1, 2].forEach(g)
const a3 = b as Foo
`t`
const a4 = b satisfies Foo
(c)
const a5 = b as const
(c)
const a6 = b as Foo<T>
(c)
const a7 = b++
(c)
x1 = a ? b : c as Foo
(d)
const a8 = b as Foo
++c
const a9 = b as Foo
!c

// What still binds: an operator after a cast, a cast in parentheses, a name with dots.
const k1 = b as Foo + 1
const k2 = (b as Foo)(c)
const k3 = b as Foo.Bar
const k4 = a + b as Foo
const k5 = b as Foo as Bar

// A `<` on a new line does not open a type's arguments (ledger R-10).
interface I1 { a: Foo
<T>(x: T): Bar }
type L1 = { (a: string): Foo
<T>(a: T): Bar }
let x2: Foo
<T>y;
declare function f1(): Foo
<T>(z);
type A1 = Foo
<T>(x: T) => x;
let x3 = y as Foo
<T>(z);
let v5: A<
B>;

// The type arguments of `new` are decided by what follows them (ledger R-09).
const n1 = new A < b;
const n2 = new A<B>;
const n3 = new A<B>(1);
const n4 = new A<B> + 1;
const n5 = new a.b.C<D, E<F>>(g) < h;
const n6 = new A<B>
(1);
const n7 = new A<B>`x`.C();
const n8 = new A<B>`x`;
const i1 = f<T> << 2;

// An assignment takes a left-hand-side expression, and `**` an update expression or
// tighter (ledger N-03, N-07). These are the forms that bind.
a.b = 1; a[0] += 2; a! = 3; (a) = 4; [a, b] = c; ({ d } = e); f().g = 1; a = b = c;
x = ++y ** 2; z = y++ ** 2; w = (-1) ** 2; v = 2 ** -1; u = a ** b ** c;
x = y as T ** 2; x = a ?? b ** 2; y = -a * b ** c;
a ? b : c = d; x = y ? z : w = 1;
for (a = 1, b = 2; ;) {}
var o1 = { a = 1 }; ({ a = 1 } = o1); [a = 1] = o1;
a ||= b; a &&= c; a ??= d; a **= 2; a >>>= 1;
x = (a, b) => a = b; f(a = 1); this.x = 1; (a as any).b = 1;
x = a! ** 2; x = a.b ** 2; x = f() ** 2; x = new A ** 2; x = a-- ** 2;
