// spec: TS-ARRAY-012(5), TS-ARRAY-012(7)
class Steps {
    index = 0;
    next() { return {done: this.index >= 4, value: this.index++}; }
    return() { console.log("closed"); throw new Error("close"); }
}
class Source {
    steps = new Steps();
    [Symbol.iterator]() { return this.steps; }
}
const s = new Source();
console.log(Array.from(s, (x, index) => { s.steps.index++; return x + index; }).join());
// > 0,3
console.log(Array.from(new Source()).join());
// > 0,1,2,3
const error = new Error("mapper");
try { Array.from(new Source(), n => { if (n === 1) throw error; return n; }); }
catch (e) { console.log(e === error); }
// > closed
// > true
