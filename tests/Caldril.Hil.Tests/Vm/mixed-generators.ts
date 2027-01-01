// spec: CMP-HIL-018(2), TS-ITERATION-007(16)
function* ordinary() { yield 2; yield 3; yield 5; }
function* relay() { yield* ordinary(); yield 7; }
const plain = ordinary();
const first = plain.next();
let sum = 0;
for (const n of plain) sum += n;
console.log(first.value, sum);
for (const n of relay()) sum += n;
console.log(first.value, sum);
// > 2 8
// > 2 25
