// spec: TS-JSON-001(46)
const data = { vals: [1, null], keep: "k", more: { keep: "nested", omit: 2 } };
console.log(JSON.stringify(data, ["more", "keep", "more"]));
console.log(JSON.stringify([{ a: 5 }], ["a"], "--"));
console.log(JSON.stringify([1], null, 12).length);
// > {"more":{"keep":"nested"},"keep":"k"}
// > [
// > --{
// > ----"a": 5
// > --}
// > ]
// > 15
