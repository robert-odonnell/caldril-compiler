// spec: OPCODE-010(8), CMP-IR-018(3)
function test(x: number) {
    console.log((x & 3) !== 0, (x & 0xffffffff) !== 0, (x & 0x80000000) !== 0, (x & 0) !== 0);
}
test(0);
test(1);
test(-2147483648);
test(4294967295);
// > false false false false
// > true true false false
// > false true true false
// > true true true false
// spec: OPCODE-010(8)
interface Flags { flags: number }
function checkFlags(item: Flags | undefined) {
    if (item === undefined) return false;
    return (item.flags & 3) !== 0;
}
console.log(checkFlags(undefined), checkFlags({flags: 3}));
// > false true
