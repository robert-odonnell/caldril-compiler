// spec: CMP-HIL-022(1), TS-DATE-001(7)
const parse = Date.parse;
const utc = Date.UTC;
console.log(["2024-01-02", "2024-01-03"].map(parse).join(","));
console.log(utc(99), utc(2020, 1, 29), utc(2024, 0, undefined));
// > 1704153600000,1704240000000
// > 915148800000 1582934400000 NaN
