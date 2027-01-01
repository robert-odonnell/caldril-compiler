// spec: CMP-HIL-018(2), TS-ITERATION-001(11)
function* values() {
    try { yield 1; yield 2; yield 3; yield 4; }
    finally { console.log("closed"); }
}
const it = values();
const first = it.next();
for (const n of it) {
    console.log(n);
    const third = it.next();
    console.log(first === third, first.value, third.value);
    break;
}
console.log(first.done, it.next().done);
// > 2
// > false 1 3
// > closed
// > false true
