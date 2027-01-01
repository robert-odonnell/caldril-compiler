// spec: CMP-HIL-022(1), TS-VALUE-014(1), TS-JSON-001(46)
const serialize = JSON.stringify;
const encode = serialize;
const make = TypeError;
let calls = 0;
function message() { ++calls; return "bad"; }
const error = make(message(), { cause: 7 });
console.log(error.name, error.message, error.cause, calls);
console.log(encode(error, ["stack"]).includes("TypeError: bad"));
console.log(error.stack?.includes(":7:"), serialize === encode);
function write(n: number) { console.log(encode({ n })); }
write(3);
console.log(encode(undefined));
const check = Array.isArray;
console.log(check([0]), check(null), check === Array.isArray);
// > TypeError bad 7 1
// > true
// > true true
// > {"n":3}
// > undefined
// > true false true
