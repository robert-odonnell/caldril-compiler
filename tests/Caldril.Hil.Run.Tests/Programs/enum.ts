enum Color { Red, Blue = 2, White = "white" }
namespace N { export const n = 3; }
console.log(Color[2], Color.White, N.n);
// > Blue white 3
