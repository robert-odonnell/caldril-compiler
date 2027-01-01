// excludes: one object, written as another type
export {};
interface Named { name: string; } interface Loose { name: string | number; }
const named: Named = { name: "Ada" }; const loose: Loose = named; loose.name = 1; console.log(typeof named.name);
// > number
