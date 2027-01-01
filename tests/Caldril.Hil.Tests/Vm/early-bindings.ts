// spec: CMP-HIL-013(4), TS-INIT-006(3)
const width = 7;
const cells = [1, 2];
function score(): number { return cells[0] * width; }
const first = score();
cells[0] = 3;
console.log(first, score());
// > 7 21
