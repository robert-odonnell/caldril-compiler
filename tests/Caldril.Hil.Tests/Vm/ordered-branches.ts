// spec: TS-PATTERN-004(4), TS-PATTERN-008(2)
function keys(reverse: boolean) {
    const row = reverse ? { b: 2, a: 1 } : { a: 3, b: 4 };
    console.log(Object.keys({ ...row }).join(), row.a);
}
keys(true);
keys(false);
function format(...items: [number, ...string[]]) {
    return String(items[0]) + items.slice(1).join(",");
}
const alias: (n: number, ...suffix: string[]) => string = format;
console.log(alias(2, "a", "b"));
// > b,a 1
// > a,b 3
// > 2a,b
