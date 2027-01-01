import { Vec2, degrees, round } from "./vector.ts";
import { Circle, Polygon, convexHull, triangleAngles, type Shape } from "./shapes.ts";

const shapes: Shape[] = [
  new Circle(new Vec2(1, 1), 2),
  new Polygon("square", [new Vec2(0, 0), new Vec2(4, 0), new Vec2(4, 4), new Vec2(0, 4)]),
  new Polygon("triangle", [new Vec2(0, 0), new Vec2(4, 0), new Vec2(0, 3)]),
  new Polygon("arrow", [new Vec2(0, 0), new Vec2(4, 2), new Vec2(0, 4), new Vec2(1, 2)]),
  Polygon.regular(6, 1),
  Polygon.regular(100, 1),
];

for (const shape of shapes) {
  const convex = shape instanceof Polygon ? ` convex=${shape.isConvex()}` : "";
  console.log(`${shape.name.padEnd(16)} area ${String(round(shape.area())).padStart(8)}  perimeter ${String(round(shape.perimeter())).padStart(7)}  centroid ${shape.centroid()}${convex}`);
}

const total = shapes.reduce((sum, s) => sum + s.area(), 0);
console.log(`total area ${round(total)}; largest ${shapes.slice().sort((a, b) => b.area() - a.area())[0].name}`);

const v = new Vec2(3, 4);
console.log(`|${v}| = ${v.length()}, angle ${round(degrees(v.angle()), 4)} degrees`);
for (const [x, y] of [[1, 0], [0, 1], [-1, 0], [0, -1], [-1, -1]]) {
  console.log(`atan2(${y}, ${x}) = ${round(degrees(Math.atan2(y, x)), 2)}`);
}
console.log(`triangle angles: ${triangleAngles(new Vec2(0, 0), new Vec2(4, 0), new Vec2(0, 3)).join(", ")}`);
console.log(`cube root of 27: ${Math.cbrt(27)}, log10(1000): ${Math.log10(1000)}, log2(1024): ${Math.log2(1024)}`);

const cloud: Vec2[] = [];
for (let i = 0; i < 20; i++) {
  cloud.push(Vec2.fromPolar(1 + (i % 4), i * 2.4));
}
const hull = convexHull(cloud);
console.log(`hull of ${cloud.length} points has ${hull.length} vertices, area ${round(new Polygon("hull", hull).area())}`);
console.log(`farthest pair distance: ${round(Math.max(...hull.flatMap((p) => hull.map((q) => p.distanceTo(q)))))}`);

try {
  new Polygon("line", [new Vec2(0, 0), new Vec2(1, 1)]);
} catch (e) {
  if (e instanceof Error) {
    console.log(`refused: ${e.message}`);
  }
}
