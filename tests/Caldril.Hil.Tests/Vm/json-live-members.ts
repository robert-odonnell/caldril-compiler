// spec: TS-JSON-001(46)
class Update {
    toJSON() { data.last = 2; return 1; }
}
const data = { first: new Update(), last: 0 };
console.log(JSON.stringify(data));
class Named {
    n = 1;
    get x() { console.log("read"); return 42; }
}
console.log(JSON.stringify(new Named(), ["x", "n", "x"]));
console.log(JSON.stringify({ x: 1 }, null, "😀😀😀😀😀extra"));
// > {"first":1,"last":2}
// > read
// > {"x":42,"n":1}
// > {
// > 😀😀😀😀😀"x": 1
// > }
