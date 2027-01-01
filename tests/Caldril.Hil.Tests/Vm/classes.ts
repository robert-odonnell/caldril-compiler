interface Counter { n: number; next(): number }
class Count {
    static made = 0;
    constructor(public n: number) { Count.made++; }
    next() { return ++this.n; }
}
class Pair extends Count {
    constructor(n: number) { super(n * 2); }
    next() { super.next(); return super.next(); }
    get current() { return this.n; }
}
function step(counter: Counter) { return counter.next(); }
const pair = new Pair(3);
console.log(step(pair), pair.current, Count.made, pair instanceof Count);
// > 8 8 1 true
