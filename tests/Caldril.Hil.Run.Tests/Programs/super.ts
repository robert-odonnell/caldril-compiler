class Base { set n(v: number) { console.log("base",v) } }
class Sub extends Base {
    set n(v: number) { console.log("sub",v) }
    f(){ super.n = 4 }
}
new Sub().f();
// > base 4
