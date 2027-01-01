const k = Symbol("key");
const o = {a:1, b:2, [k]:3};
const {a, [k]:x,...r} = o;
console.log(r, x);
const get = Object.getOwnPropertyDescriptor({get x(){return 4}}, "x")!.get!;
console.log(get.name, get.length);
// > { b: 2 } 3
// > get x 0
