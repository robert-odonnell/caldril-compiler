// spec: TS-TOKEN-006(8), TS-TOKEN-006(9)
const first = Symbol("same");
const second = Symbol("same");
const call = Symbol("call");
class Box {
    static [first] = 2;
    static get [second]() { return Box[first] + 1; }
    static set [second](v: number) { Box[first] = v - 1; }
    static [call]() { return Box[second]; }
    get [first]() { return 9; }
}
class Child extends Box {}
console.log(Box[first], Box[second], new Box()[first]);
Box[second] = 7;
Child[first] = 10;
console.log(Box[first], Box[call](), Child[first]);
// > 2 3 9
// > 6 7 10
export {};
