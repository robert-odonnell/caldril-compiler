// spec: TS-RECORD-004(27), TS-PATTERN-004(4)
class Parent { x = 1; constructor(public k: string, readonly z = 4) {} }
class Child extends Parent { y = 2; constructor(public q: number) { super("s"); } w = 3; }
const child = new Child(5);
const { z, ...rest } = child as Parent;
rest.x++;
child.q++;
console.log(rest, Object.keys(rest).join(), Object.hasOwn(rest, "q"));
console.log(JSON.stringify({ id: 0, ...rest }));
const data = { n: 1, m: 2 };
const one = { id: 0, ...data }, two = { a: 3, ...one, z: 4 };
console.log(Object.keys(one).join(), Object.keys(two).join());
// > { k: "s", x: 2, q: 5, y: 2, w: 3 } k,x,q,y,w true
// > {"id":0,"k":"s","x":2,"q":5,"y":2,"w":3}
// > id,n,m a,id,n,m,z
export {};
