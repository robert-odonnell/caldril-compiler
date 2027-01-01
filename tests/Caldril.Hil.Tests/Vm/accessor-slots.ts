// spec: TS-SYNTAX-014(13)
class Counter {
    i = 2;
    get value(): number { return this.i + 1; }
    set value(x: number) { this.i = x - 1; }
}
function update(x: { value: number }) { x.value += 4; return x.value; }
const c = new Counter();
console.log(update(c), c.i);
// > 7 6

// spec: TS-FUNCTION-011(3)
type Either = ((x: number) => string) | ((x: number, y: number) => number[]);
function show(f: Either) { const r = f(3, 5); console.log(typeof r === "string" ? r : r.join()); }
show((x: number) => "v" + x);
show((x, y) => [x, y]);
// > v3
// > 3,5

// spec: TS-FUNCTION-009(26)
function log(...x: unknown[]): void { console.log(x.length); }
const forward = (l = log): void => l("default", 2); forward(); forward(log);
// > 2
// > 2
