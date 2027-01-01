// spec: TS-DATE-001(7)
for (const text of ["January 2020", "2020/01", "Jan 1 12 PM", "Jan 1 12:34", "2020", "2020-01"])
    console.log(new Date(text).getTime());
// > NaN
// > NaN
// > NaN
// > NaN
// > 1577836800000
// > 1577836800000
