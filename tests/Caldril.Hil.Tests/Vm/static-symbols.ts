// spec: TS-TOKEN-006(11), TS-PATTERN-025(8)
class Tagged {
    static n = 3;
    static [Symbol.toStringTag] = "tag";
}
const snapshot = { ...Tagged };
console.log(snapshot.n, snapshot[Symbol.toStringTag], Object.keys(snapshot));
// > 3 tag ["n"]
