// spec: TS-FUNCTION-009(13)
const text = new Error("x").toString;
const { toString: other } = new RangeError("y");
console.log(text === other);
try { console.log(other()); } catch (e) { console.log(e instanceof TypeError); }
// > true
// > true
