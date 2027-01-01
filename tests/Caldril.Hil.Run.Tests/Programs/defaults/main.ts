// What `export default` keeps, a name with two meanings, namespaces as values and a class of another file with a symbol as a key.
import size, { grow, now } from "./size.ts";
import part from "./part.ts";
import * as sizes from "./size.ts";
import { again, Cat, N, tag } from "./all.ts";
console.log(size, now, sizes.default, again, part);
grow();
console.log(size, now, sizes.default, again, part);
const cat: Cat = { id: "x" };
console.log(Cat.one(1), cat.id, new N.K()[tag], N.first(3));
for (const k in N.E) console.log(k);
const { f = grow }: { f?: () => void } = {};
console.log(f === grow, Object.keys(sizes.Unit).join());
// > 2 2 2 2 1
// > 2 3 2 2 1
// > 1 x 4 4
// > 0
// > A
// > true 0,Metre
