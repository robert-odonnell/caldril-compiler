// spec: TS-ITERATION-005(18)
function close(it: Iterator<number>) {
    if (it.return !== undefined) { it.return(); return "closed"; }
    return "none";
}
function* values() {
    try { yield 1; }
    finally { console.log("finish"); }
}
const started = values();
started.next();
console.log(close(started), close([2].values()), close({
    next() { return { done: true, value: 3 }; },
    return() { console.log("custom"); return { done: true, value: 4 }; }
}));
// > finish
// > custom
// > closed none closed
