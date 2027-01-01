// Function.prototype.toString when the host has no source text.
function f(x: number) { return x }
console.log(f.toString(), String(function () {}));
Object.defineProperty(f, "name", { get() { throw 1 } });
console.log(String(f));
// > function f() { [native code] } function () { [native code] }
// > function f() { [native code] }
