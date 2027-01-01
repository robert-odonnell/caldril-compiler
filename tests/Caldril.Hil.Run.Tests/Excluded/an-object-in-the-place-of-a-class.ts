// excludes: an object in the place of a class
export {};
class Point { x = 0; go() { return "class"; } }
const p: Point = { x: 1, go() { return "object"; } }; console.log(p.go(), p instanceof Point);
// > object false
