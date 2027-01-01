// excludes: a view that can stop being true
export {};
interface Shown { a: number; } interface Asked { a: number; b?: string; }
const all: { a: number; b?: string | number } = { a: 1, b: "x" }; const shown: Shown = all; const asked: Asked = shown; console.log(typeof asked.b); all.b = 5; console.log(typeof asked.b);
// > string
// > number
