// excludes: copying what the type does not show
export {};
interface Shown { a: number; } const all = { a: 1, secret: 2 }; const shown: Shown = all; const copy = { ...shown }; console.log(Object.keys(copy).join());
// > a,secret
