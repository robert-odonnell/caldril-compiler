// spec: TS-JSON-001(46), TS-VALUE-014(1)
const error = new Error("before");
error.message = "after";
const text = JSON.stringify(error, ["message", "stack", "name"]);
console.log(text.includes('"message":"after"'), text.includes('"stack":"Error: before\\n    at '));
console.log(JSON.stringify(error));
console.log(JSON.stringify(new Map([["x", 1]]), ["size", "x"]));
console.log(JSON.stringify(/a/, ["lastIndex", "source"]));
// > true true
// > {}
// > {"size":1}
// > {"lastIndex":0,"source":"a"}
