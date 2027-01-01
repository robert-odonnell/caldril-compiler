// `<<` opens two angle-bracket lists where the reference parser reads it so (ledger
// R-05), and is a shift everywhere else.

type R1 = ReturnType<<T>(x: T) => number>;
declare const i1: import("module").Modifier<<T>(x: T) => T>;
let v1: A<<T>() => void>; function g1<T = A<<U>() => void>>() {}
let v2: A<B<<T>() => void>>;
class K1 extends B<I<<T>() => void>> {}
let v3 = x as A<<T>() => void>; let v4 = <A<<T>() => void>>x; import("m").then<<T>() => void>();

const d1 = f<<T>(x: T) => void>(1);
a<<T>(x: T) => void>`x`;
a?.<<T>() => void>();
enum E1 { A = 1 << 2, B = A<<T>() => void> }
const n1 = new A<<T>(x: T) => void>();
const n2 = new A<<T>() => void>;
const n3 = new A<<T>() => void>(1) << 2;

// Shifts and comparisons.
const s1 = b << c; let s2 = x <<= 2;
const s3 = new A << 2;
const s4 = new A << b > (c);
const s5 = new A<B>(1) << 2;
const s6 = new A<B> << 2;
let s7 = a < b << c; let s8 = a << b > c; let s9 = a <<T>(b);
function h1(a: A<<T>() => void>, b = c << d) {}
