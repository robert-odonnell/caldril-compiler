class C { #p = 1; has(o: any) { return #p in o } }
const c = new C();
console.log(c.has(c), c.has({"#p":2}), Object.keys(c));
// > true false []
