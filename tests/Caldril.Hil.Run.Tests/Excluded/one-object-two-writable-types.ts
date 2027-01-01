// excludes: one object, two writable types
export {};
// Nobody writes through the second type here, and whoever gets the object could.
interface Named { name: string; } interface Loose { name: string | number; }
export const widen = (named: Named): Loose => named; const named: Named = { name: "Ada" }; const loose = widen(named); console.log(loose === named, loose.name);
// > true Ada
