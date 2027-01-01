// excludes: a class's accessor where the type shows data
export {};
class Gauge { reads = 0; get size() { return ++this.reads; } }
const gauge = new Gauge(), p: { readonly size: number } = gauge; console.log(p.size, p.size, gauge.reads);
// > 1 2 2
