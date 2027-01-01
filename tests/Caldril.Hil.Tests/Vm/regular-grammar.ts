// spec: INTRINSIC-014(2)
console.log(/\]\{\}/.test("]{}"), /\-\!\:/.test("-!:"), /\cA/.test("\x01"));
// > true true true
function check(source: string) {
    try { return new RegExp(source).test("]"); }
    catch (e) { return e instanceof SyntaxError; }
}
console.log(check("]"), check("a{"), check("(?=x)*"), check("\\e"), check("\\]"));
// > true true true true true

const letter = "\\p{" + "Lu}";
const flags = "d" + "u";
console.log(RegExp("^" + letter + "$", flags).test("A"));
for (const text of ["^\\p{Lu}$", "😀\\P{Lu}"]) {
    try { new RegExp(text); }
    catch (e) { console.log(e instanceof SyntaxError && e.message.includes("needs the u flag")); }
}
// > true
// > true
// > true
