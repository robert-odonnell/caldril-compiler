// Two labels of one loop, numbers from long texts, and timers that take turns.
let i = 0, s = "";
A: B: for (; i < 5; i++) { if (i === 1) continue A; if (i === 3) continue B; if (i === 4) break A; s += i; }
console.log(s, i);
console.log(Number("0x20000000000003"), parseInt("123456789012345678901234567890"), parseInt("20000000000003", 16), Number(2n ** 64n + 1n));
let ticks = 0;
const self = setInterval(() => { console.log(++ticks); if (ticks === 2) clearInterval(self); }, -0.5);
const other = setInterval(() => console.log("other"), -1);
setTimeout(() => clearInterval(other));
// > 02 4
// > 9007199254740996 1.2345678901234568e+29 9007199254740996 18446744073709552000
// > 1
// > other
// > 2
