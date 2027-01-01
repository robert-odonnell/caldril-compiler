// spec: CMP-HIL-012(3), TS-VALUE-014(1)
let make = Error;
function change() { make = TypeError; return "first"; }
console.log(make(change()).name, make("second").name);
const { stringify } = JSON;
console.log(stringify(make("bad"), ["stack"]).includes("TypeError: bad"));
// > Error TypeError
// > true
