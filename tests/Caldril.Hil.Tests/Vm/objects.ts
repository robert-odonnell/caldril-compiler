function move(point: { x: number }) { point.x += 2; }
const p = { x: 4, y: "north" };
move(p);
console.log(p.x, p.y);
// > 6 north
