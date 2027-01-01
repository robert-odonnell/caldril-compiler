// spec: TS-REGEXP-011(2), TS-REGEXP-010(2)
function make(re: RegExp, flags?: string) {
    const a = RegExp(re, flags);
    const b = new RegExp(re, flags);
    console.log(a === re, a.lastIndex, b === re, b.lastIndex, b.flags);
}
function pieces(limit?: number) { return "a,b".split(/,/, limit).join(":"); }
const pattern = /x/g;
pattern.lastIndex = 2;
make(pattern);
make(pattern, "i");
console.log(RegExp(pattern) === pattern, new RegExp("x", undefined).source);
console.log(pieces(), pieces(0), pieces(1));
// > true 2 false 0 g
// > false 0 false 0 i
// > true x
// > a:b  a
