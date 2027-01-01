// spec: TS-PATTERN-017(4,9,10)
function* source() {
    try {
        yield undefined;
        console.log("second");
        yield 2;
        yield 3;
    } finally {
        console.log("close");
    }
}
function first() { console.log("default"); return 1; }
const [x = first(), y] = source();
console.log(x, y);
// > default
// > second
// > close
// > 1 2
const [, ...rest] = source();
console.log(rest.join());
// > second
// > close
// > 2,3
