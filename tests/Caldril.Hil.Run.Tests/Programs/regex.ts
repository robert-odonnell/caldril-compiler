const r = /a(.)/g;
console.log(r.test("xab"), r.lastIndex, r.test("xab"), r.lastIndex);
console.log("a1a2".replace(r, "b$1"), "ab".replace(/./g, c => c+c));
console.log([..."aa".matchAll(/a/g)].map(x => x.index));
console.log("a1a2".match(r), /z/.exec("none"));
// > true 3 false 0
// > b1b2 aabb
// > [0, 1]
// > ["a1", "a2"] null
