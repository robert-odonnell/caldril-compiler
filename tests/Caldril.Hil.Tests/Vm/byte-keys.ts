// spec: INTRINSIC-013(3), VM-VAL-008(3)
function get(v: Uint16Array, i: number): number | undefined { return v[i]; }
interface Tables { left: number[]; right: number[] }
function read(t: Tables, key: "left" | "right"): number { return t[key][0]; }
const lanes = new Uint16Array([33, 44]);
console.log(lanes[0], get(lanes, -0), get(lanes, 1.5), get(lanes, 2));
const table = { left: [7], right: [8] };
const swapped = { right: [9], left: [10] };
console.log(read(table, "left"), read(swapped, "left"), read(table, "right"));
// > 33 33 undefined undefined
// > 7 10 8
