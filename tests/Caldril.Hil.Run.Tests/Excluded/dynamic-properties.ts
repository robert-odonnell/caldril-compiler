// excludes: `delete`
export {};
// spec: CMP-HIL-006(22)
function update(key: "left" | "right") {
    const point: { left?: number, right?: number } = { left: 1, right: 2 };
    const alias = point;
    delete alias[key];
    console.log(key in point, delete point[key], Object.keys(point).join());
    point[key] = 3;
    console.log(alias[key], Object.keys(alias).join());
}
update("left");
update("right");
// > false true right
// > 3 right,left
// > false true left
// > 3 left,right
