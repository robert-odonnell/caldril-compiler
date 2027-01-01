const proto = { x: 1, get y() { return this.x }, set y(n) { this.x = n } };
const o: any = { __proto__: proto, 2: true, 1: "a" };
o.y = 4;
console.log(o.y, proto.x, "y" in o, {...o});
delete o.x;
console.log(o.y, [0,,undefined, null], "a😀".length);
o.self = o;
console.log(o);
// > 4 1 true { "1": "a", "2": true, x: 4 }
// > 1 [0, <hole>, undefined, null] 3
// > { "1": "a", "2": true, self: { "1": "a", "2": true, self: { "1": "a", "2": true, self: { "1": "a", "2": true, self: {...} } } } }
