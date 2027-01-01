// ECMA-402, PartitionNumberPattern and PartitionDateTimePattern.
const format = new Intl.NumberFormat("de-DE", { minimumFractionDigits: 2 });
console.log(format.format(1234.5), format.format === format.format);
console.log(format.formatToParts(321).map(p => p.type).join("/"));
console.log((7500n).toLocaleString("en-US"));
const date = new Intl.DateTimeFormat("en-US", { timeZone: "UTC", year: "numeric" });
console.log(date.format(0), new Temporal.PlainDate(1985, 12, 30).toLocaleString("en-US", { year: "numeric" }));
// > 1.234,50 true
// > integer/decimal/fraction
// > 7,500
// > 1970 1985
