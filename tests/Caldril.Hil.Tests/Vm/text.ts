const s = " Hello ".trim().toUpperCase();
const n = Math.max(3, Math.floor(Number("4.25")));
console.log(s[1], s.slice(2), s.length, s.includes("LL"), n.toFixed(2));
// > E LLO 5 true 4.00
function hex(value: number): string { return value.toString(16); }
console.log(hex(255), hex(-12.5), hex(0.0625));
// > ff -c.8 0.1
