// excludes: an object said to be one that nothing tells
// spec: CMP-HIL-006(48)
export {};
interface Shape { size: number }
interface Named extends Shape { name: string }
function describe(shape: Shape) {
    const claimed = shape as Named;
    const alias = claimed;
    console.log(shape === claimed, alias.size + 1, alias.name, typeof claimed.name);
}
const one = { size: 3, name: "Ada" };
const two = { size: 2, name: 11 };
describe(one);
describe(two);
describe({ size: 0 });
describe(one);
// > true 4 Ada string
// > true 3 11 number
// > true 1 undefined undefined
// > true 4 Ada string
