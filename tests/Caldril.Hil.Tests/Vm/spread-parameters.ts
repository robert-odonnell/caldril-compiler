// spec: TS-PATTERN-012(14), TS-PATTERN-012(23)
class Point {
    constructor(public x: number, public y: number) {}
    move(x: number, y: number, ...more: number[]) { this.x += x; this.y += y + more.length; }
    static make(x: number, y: number) { return new Point(x, y); }
}
const pair: [number, number] = [2, 4];
const p = new Point(...pair);
p.move(...pair, 3, 4);
console.log(p.x, p.y, Point.make(...pair).y);
function counter(n = 6) { return () => ++n; }
const next = counter();
console.log(next(), next());
console.log(String.fromCodePoint(...[65, 66]), ...pair);
// > 4 10 4
// > 7 8
// > AB 2 4
