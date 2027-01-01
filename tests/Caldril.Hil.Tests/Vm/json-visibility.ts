// TS-JSON-002(4), TS-LIBRARY-011(34). TS access modifiers survive lowering for VM output.
class Visible { constructor(private secret: number) {} protected hidden = 2; x = 1; }
const held: unknown = new Visible(7);
console.log(JSON.stringify(held));
console.log(JSON.stringify(held, ["secret", "hidden", "x"]));
console.log(held);
class Conversion { private secret = 8; toJSON(): number { return this.secret; } }
console.log(JSON.stringify(new Conversion()));
// > {"x":1}
// > {"x":1}
// > Visible { x: 1 }
// > 8
// TS-JSON-002(4). Inherited visibility must not hide public derived fields.
class Derived extends Visible { private other = 9; y = 2; }
const derived: unknown = new Derived(3);
console.log(JSON.stringify(derived));
console.log(JSON.stringify(derived, ["hidden", "other", "y", "x"]));
console.log(JSON.stringify(derived, (key: string, value: unknown) => value));
// > {"x":1,"y":2}
// > {"y":2,"x":1}
// > {"x":1,"y":2}
