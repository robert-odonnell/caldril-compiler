// excludes: a method taken from its object
export {};
class Point { x = 1; go(): string { return typeof this; } }
const point = new Point(); const go = point.go; console.log(point.go(), go());
// > object undefined
