// spec: CMP-IR-018(3)
function bucket(n: number, d: number): number { return Math.floor(n / d); }
function combine(n: number): number { return (n >>> 1) ^ 0xf0000000; }
let sequence = 0;
function ordinal(): number { return ++sequence; }
console.log(bucket(ordinal(), ordinal()), sequence, bucket(-7, 3));
console.log(combine(-1), combine(0));
// > 0 2 -3
// > -1879048193 -268435456
