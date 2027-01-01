// excludes: changing a prototype
export {};
class Point { constructor(public x: number) {} go() { return this.x; } }
const p = new Point(2); console.log(p.go()); Point.prototype.go = function () { return this.x * 10; }; console.log(p.go());
const plain: any = { x: 5 }; Object.setPrototypeOf(plain, Point.prototype); console.log(plain.go(), plain instanceof Point);
// > 2
// > 20
// > 50 true
