// Temporal, AddDurationToDate and DifferenceTemporalPlainDate.
const leap = Temporal.PlainDate.from("2024-01-31").add({ months: 1 });
console.log(leap.toString(), leap.dayOfYear, leap.daysInMonth);
console.log(leap.until("2025-02-28", { largestUnit: "years" }).toString());
try { leap.with({ year: 2025 }, { overflow: "reject" }); } catch (e) { console.log(e.name); }
// > 2024-02-29 60 29
// > P11M30D
// > RangeError
