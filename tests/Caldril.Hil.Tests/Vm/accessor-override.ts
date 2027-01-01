// spec: TS-CLASS-013(7), TS-SYNTAX-014(13)
class Base {
    get x() { return 3; }
    set x(n: number) { console.log("base", n); }
}
class Derived extends Base {
    override set x(n: number) { console.log("derived", n); }
}
const d = new Derived();
const a: Base = d;
console.log(d.x, a.x);
a.x = 5;
class Reader extends Derived {
    override get x() { return 6; }
}
const b: Base = new Reader();
console.log(b.x);
try { b.x = 7; } catch (e) { console.log(e instanceof TypeError); }
// > undefined undefined
// > derived 5
// > 6
// > true
class StaticBase { static get value() { return 1; } }
class StaticChild extends StaticBase { static override set value(n: number) { console.log(n); } }
StaticChild.value = 9;
console.log(StaticChild.value, StaticBase.value);
// > 9
// > undefined 1
