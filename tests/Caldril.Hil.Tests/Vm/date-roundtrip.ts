// spec: TS-DATE-001(7)
for (const time of [-8640000000000000, -62198755200000, -62167219200000, -1000, 0, 1728000000000, 253402300800000, 8640000000000000]) {
    const date = new Date(time);
    console.log(Date.parse(date.toString()) === time, Date.parse(date.toUTCString()) === time);
}
console.log(Date.parse("1"), Date.parse("12/31/1999"), Date.parse("2020-1-1"));
console.log(Date.parse("2023-2-29"), Date.parse("2024-2-29"));
// > true true
// > true true
// > true true
// > true true
// > true true
// > true true
// > true true
// > true true
// > NaN 946598400000 1577836800000
// > NaN 1709164800000
