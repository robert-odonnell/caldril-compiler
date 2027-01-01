// spec: TS-ASSIGN-024(1)
function wrap<T>(value: T): T[] { return [value]; }
interface Point { x: number; label?: string }
const item = { x: 2 };
const points: Point[] = wrap(item);
console.log(points[0] === item, points[0].label);
points[0].label = "ok";
console.log(points[0].x, points[0].label);
// > true undefined
// > 2 ok

// spec: TS-PATTERN-008(2)
function list<T>(...xs: T[]): T[] { return xs; }
const pair: (x: number, y: number) => number[] = list;
const first = pair(1, 2);
first.push(3);
console.log(first.join(), pair(4, 5).join());
// > 1,2,3 4,5
export {};
