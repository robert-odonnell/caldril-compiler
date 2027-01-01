// spec: TS-DATE-001(7)
for (const text of ["12:34", "12 PM", "03:04:05Z", "July 4", "3 Jan", "1/1", "3/4 12:34", "Feb 29"]) {
    console.log(Number.isNaN(Date.parse(text)), new Date(text).toString());
}
// > true Invalid Date
// > true Invalid Date
// > true Invalid Date
// > true Invalid Date
// > true Invalid Date
// > true Invalid Date
// > true Invalid Date
// > true Invalid Date
