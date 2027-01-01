// spec: TS-PATTERN-025(8), TS-TOKEN-006(11)
const token = Symbol("token");
class Parent {
    static before = 1;
    static [token] = 2;
    static after = 3;
}
class Child extends Parent { static own = 4; }
const copy = { ...Parent };
Parent[token] = 5;
Child[token] = 6;
const latest = { ...Parent };
const other = { ...Child };
console.log(copy[token], latest[token], other[token]);
console.log(Object.keys(latest), Object.keys(other));
// > 2 5 6
// > ["before", "after"] ["own"]
