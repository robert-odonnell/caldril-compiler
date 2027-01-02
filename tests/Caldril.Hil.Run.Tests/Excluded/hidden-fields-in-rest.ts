// excludes: copying what the type does not show
export {};
// spec: CMP-HIL-006(47)
const original = { a: 1, hidden: "text", b: 2, c: 3 };
const shown: { a: number, b: number, c: number } = original;
const { a: first, c, ...rest } = shown;
rest.b = 7;
console.log(first, c, rest.b, original.b);
console.log(Object.keys(rest).join(), Object.keys(original).join());
// > 1 3 7 2
// > hidden,b a,hidden,b,c
