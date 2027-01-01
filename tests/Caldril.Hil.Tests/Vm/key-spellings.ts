// spec: TS-TOKEN-006(11), TS-PATTERN-004(4)
const text = { "[Symbol.iterator]": 1 };
console.log(Object.hasOwn(text, "[Symbol.iterator]"), Symbol.iterator in text);
console.log(Object.keys(text).join());
class Example {
    #bar = 0;
    ["foo.#bar"] = 1;
    ["[Symbol.iterator]"] = 2;
    ["#bar"] = 3;
    read() { return this.#bar; }
}
const example = new Example();
console.log(Object.keys(example).join());
console.log(example.read(), example["foo.#bar"], example["[Symbol.iterator]"], example["#bar"]);
console.log(Symbol.iterator in example);
const copy = { ...example };
console.log(Object.keys(copy).join());
// > true false
// > [Symbol.iterator]
// > foo.#bar,[Symbol.iterator],#bar
// > 0 1 2 3
// > false
// > foo.#bar,[Symbol.iterator],#bar
class Same {
    #x = 4;
    ["Same.#x"] = 5;
    read() { return this.#x; }
}
const same = new Same();
console.log(same.read(), same["Same.#x"], Object.keys(same).join());
// > 4 5 Same.#x
