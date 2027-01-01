// ECMA-262 20.2.1.1.1, CreateDynamicFunction.
var amount = 6;
function make(amount) { return new Function("factor = 2", "return factor * amount"); }
console.log(make(1)(), Function("a", "b", "return a * b")(3, 5));
let Generator = (function*(){}).constructor;
console.log(Generator("yield 4")().next().value);
try { Function("/*", "*/return 1"); } catch (error) { console.log(error.name); }
// > 12 15
// > 4
// > SyntaxError
