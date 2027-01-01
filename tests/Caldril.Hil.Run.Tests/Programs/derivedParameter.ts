// Instance elements follow super and precede the parameter assignment.
class Base { constructor() { console.log("base") } }
class Child extends Base {
    field = this.x;
    constructor(public x: number) { super() }
}
const child = new Child(4);
console.log(child.field, child.x, Object.keys(child));
// > base
// > undefined 4 ["x", "field"]
