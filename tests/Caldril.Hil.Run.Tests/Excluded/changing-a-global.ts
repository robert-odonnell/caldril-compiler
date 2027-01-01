// excludes: changing a global
export {};
const max = Math.max; Math.max = (...n: number[]) => max(...n) + 100; console.log(Math.max(1, 2)); Math.max = max; console.log(Math.max(1, 2));
// > 102
// > 2
