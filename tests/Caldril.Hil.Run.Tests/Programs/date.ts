// TimeClip and MakeDay normalize months and days before clipping.
const d = new Date(Date.UTC(2000, 2, 0));
console.log(d.toISOString(), d.getUTCDate(), d.getTimezoneOffset());
console.log(new Date(-1).toISOString(), new Date(8640000000000000).toISOString());
console.log(Date.parse("1970-01-01T01:00:00+01:00"), new Date(NaN).toJSON());
try { new Date(NaN).toISOString() } catch(e:any) { console.log(e.name) }
setTimeout(() => console.log(Date.now()), 30000);
// > 2000-02-29T00:00:00.000Z 29 0
// > 1969-12-31T23:59:59.999Z +275760-09-13T00:00:00.000Z
// > 0 null
// > RangeError
// > 30000
