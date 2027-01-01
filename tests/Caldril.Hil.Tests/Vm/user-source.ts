// spec: TS-ITERATION-005(23)
class Steps {
    i = 0;
    next() { return { done: this.i === 3, value: ++this.i }; }
    return() { console.log("close", this.i); return { done: true, value: 0 }; }
}
class Source {
    [Symbol.iterator]() { return new Steps(); }
}
const source = new Source();
for (const n of source) {
    if (n === 2) break;
    console.log(n);
}
// > 1
// > close 2
console.log([...source].join());
// > 1,2,3
