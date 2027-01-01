// Source includes internal trivia. The static modifier belongs to the class.
class Counter { static tick(x) { return x  +  1; } }
const tick = Counter.tick;
const registry = { [tick]: 9 };
console.log(String(tick));
console.log(registry["tick(x) { return x  +  1; }"]);
console.log(String((q) => /* keep */ q));
// > tick(x) { return x  +  1; }
// > 9
// > (q) => /* keep */ q

class Sample {
    #value = 11;
    read(owner) { return owner?.next.#value; }
    static constructor() { return 14; }
}
const sample = new Sample();
console.log(sample.read({ next: sample }), sample.read(null), Sample.constructor());
// > 11 undefined 14
