// A call takes the parameters, a generator's too: only its body waits for `next` (FunctionDeclarationInstantiation).
const g = function* (a: any, [b] = a, c = (console.log("taken"), 1)) { console.log("body", a, b, c); yield a; };
const i = g([1]); console.log("called"); i.next();
const t = (f: () => any) => { try { return f(); } catch (e: any) { return e.name; } };
console.log(t(() => g(null)), t(() => (async function* ({ a }: any) { yield a; })(null)));
// A default can use what comes before it, and not itself or what comes after.
console.log(t(() => ((x: any = y, y?: any) => x)()), t(() => ((x: any = x) => x)()), t(() => ((x: any, y: any = x) => y)(3)));
console.log(t(() => ((x: any = () => y, y: any = 2) => x())()), t(() => (({ a = b }: any = {}, b?: any) => a)()), t(() => ((x: any = y, y?: any) => x)(1, 2)));
// > taken
// > called
// > body [1] 1 1
// > TypeError TypeError
// > ReferenceError ReferenceError 3
// > 2 ReferenceError 1
