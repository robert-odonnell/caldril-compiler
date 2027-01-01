// `var`, functions, enums and namespaces are members of the global object, and `let`, `const` and classes are not.
var inBlock: number; { var inBlock = 1; let hidden = 1; } let changing = 1; const kept = 1; class Made { static one = 1; }
function always() { return changing; } enum Kinds { a = "a" } namespace Named { export const inside = 1; } for (var each of [1]); var { taken, ...others } = { taken: 1, b: 2 };
interface OnlyType { } declare var promised: number; declare function given(): void; declare class Ready { a: number; } declare namespace There { const deep: number; }

// Names that get another value: the function and the class are only what they start with.
replaced(); function replaced() { } replaced = always; globalThis.always; function byMember() { } globalThis.byMember = always; class Swapped { } Swapped = Made; new Swapped();
function outer() { inner(); function inner() { } inner = always; return inner; }

// What the runtime has: read where it is, asked for by `typeof`, or made by giving it a value.
promised; given(); new Ready().a; There.deep; typeof missing; typeof promised; missing; missing = 1; var name = "a"; delete missing;
