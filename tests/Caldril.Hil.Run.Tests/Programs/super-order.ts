// The base is saved before converting the key. The key is converted once.
let conversions = 0;
const object = {
    __proto__: { value: 8 },
    increase() {
        const key = { toString() {
            conversions++;
            Object.setPrototypeOf(object, { value: 77 });
            return "value";
        }};
        return ++super[key as any];
    }
};
console.log(object.increase(), conversions);
// > 9 1
class Start {}
let keys = 0;
class End extends Start {
    constructor() {
        try { super[++keys]; } catch (e) { console.log(e instanceof ReferenceError, keys); }
        super();
    }
}
new End();
// > true 0
