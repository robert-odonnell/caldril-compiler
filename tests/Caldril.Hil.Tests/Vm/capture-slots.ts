// spec: TS-REGEXP-004(9), TS-REGEXP-004(11), TS-REGEXP-007(1)
const found = "r".match(/(r)(s)?(t)?/)!;
const [, initial, other = "-"] = found;
console.log(initial, other, found.slice(0, 2).join(":"));
found[2] = "s";
console.log(found[2], found[3] ?? "-");
found[3] ??= "t";
const list: string[] = found;
list.push("u");
console.log(list === found, found.join(":"));
// > r - r:r
// > s -
// > true r:r:s:t:u
