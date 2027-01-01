// spec: TS-MODULE-014(21)
namespace Outer.Inner {
    export function f(n: number) { return f.k + n; }
    export namespace f { export const k = 3; }
}
console.log(Outer.Inner.f(1), Outer.Inner.f.k);
// > 4 3
