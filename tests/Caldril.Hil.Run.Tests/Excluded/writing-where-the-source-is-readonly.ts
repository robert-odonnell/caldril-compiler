// excludes: writing where the source is readonly
export {};
interface Fixed { readonly x: number; } interface Point { x: number; }
const fixed: Fixed = { x: 1 }; const point: Point = fixed; point.x = 2; console.log(fixed.x);
// > 2
