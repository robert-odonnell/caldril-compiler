// spec: TS-PATTERN-025(8), TS-PATTERN-004(4)
class A { static a = 1; static b = 2; }
class B { static b = 3; static a = 4; }
function pick(first: boolean) { return { head: 0, ...(first ? A : B), tail: 5 }; }
const left = pick(true), right = pick(false);
Object.keys(right).reverse();
right.a++;
console.log(Object.keys(left).join(), Object.keys(right).join());
console.log(Object.values(right).join(), JSON.stringify(right));
console.log(right);
console.log(Object.keys({ before: 6, ...right }).join());
// > head,a,b,tail head,b,a,tail
// > 0,3,5,5 {"head":0,"b":3,"a":5,"tail":5}
// > { head: 0, b: 3, a: 5, tail: 5 }
// > before,head,b,a,tail
export {};
