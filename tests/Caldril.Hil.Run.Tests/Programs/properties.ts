// OrdinaryOwnPropertyKeys and ArraySetLength
let o:any = {b: 0, 3: 1, 1: 0, "01": 2, [Symbol("x")]: 1};
delete o.b; o.b = 3;
console.log(Reflect.ownKeys(o), Object.keys(o));
Object.defineProperty(o, "z", {value: 1});
console.log(Object.getOwnPropertyDescriptor(o, "z"), Reflect.set(o, "z", 5));
Object.freeze(o);
console.log(Object.isFrozen(o), Reflect.deleteProperty(o, "b"));
let a = [1,2,3,4];
Object.defineProperty(a, "1", {configurable:false});
console.log(Reflect.defineProperty(a, "length", {value:0,writable:false}), a, a.length);
try { a.push(5) } catch(e:any) { console.log(e.name) }
// > ["1", "3", "01", "b", Symbol(x)] ["1", "3", "01", "b"]
// > { value: 1, writable: false, enumerable: false, configurable: false } false
// > true false
// > false [1, 2] 2
// > TypeError
