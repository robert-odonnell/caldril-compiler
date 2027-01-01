// spec: TS-CLASS-005(1), TS-PATTERN-004(4)
function makeBox(scale: number) {
    let log = "";
    return {
        n: 2,
        get size() { log += "r"; return this.n * scale; },
        set size(v: number) { log += "w"; this.n = v / scale; },
        trace() { return log; },
    };
}
const box = makeBox(3);
box.size += 6;
console.log(Object.keys(box).join(), box.trace(), box.n);
// > n,size,trace rw 4
const copy = { ...box };
box.size = 18;
console.log(copy.size, box.size, box.trace());
// > 12 18 rwrwr
