// spec: TS-DATE-001(7)
for (const text of ["123-no", "2024-02-31Tinvalid", "not 1 date", "2025-0", "2000/01/56",
    "2001-01-01T00:00:00Zx", "20000", "32 Feb 2000", "2020-01-01 10:77", "12:61", ""]) {
    const value = new Date(text);
    console.log(Number.isNaN(Date.parse(text)), Number.isNaN(value.getTime()), value.toString());
}
for (const text of ["01-Jan-1970", "2024.2.9", "1/1/99", "1/1/49", "12/31/50", "02/29/24 1:15 PM", "2023-10-10Z"])
    console.log(Date.parse(text));
// > true true Invalid Date
// > true true Invalid Date
// > true true Invalid Date
// > true true Invalid Date
// > true true Invalid Date
// > true true Invalid Date
// > true true Invalid Date
// > true true Invalid Date
// > true true Invalid Date
// > true true Invalid Date
// > true true Invalid Date
// > 0
// > 1707436800000
// > 915148800000
// > 2493072000000
// > -599702400000
// > 1709212500000
// > 1696896000000
