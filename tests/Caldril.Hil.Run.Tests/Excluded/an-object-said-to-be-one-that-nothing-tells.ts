// excludes: an object said to be one that nothing tells
export {};
interface Shape { size: number; } interface Named extends Shape { name: string; }
const shape: Shape = { size: 1 }; console.log((shape as Named).name);
// > undefined
