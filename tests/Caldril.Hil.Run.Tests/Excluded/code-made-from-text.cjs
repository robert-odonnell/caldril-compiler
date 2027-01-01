// excludes: code made from text
// spec: CMP-HIL-006(1). A host without a compiler refuses even a direct eval.
try { eval("1"); throw new Error("unexpected compiler"); }
catch (error) { if (!(error instanceof EvalError)) throw error; }
var o = { a: 1 }, a = "outside"; with (o) { a = 2; var b = a; } console.log(o.a, a, b);
// > 2 outside 2
