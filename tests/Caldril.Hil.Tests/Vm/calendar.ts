// spec: TS-DATE-001(7), TS-DATE-001(23)
const d = new Date("2000-02-29T23:15:16.12-0200");
console.log(d.toISOString(), d.getUTCDay(), d.getUTCMonth());
// > 2000-03-01T01:15:16.120Z 3 2
const copy = new Date(d);
console.log(copy === d, copy.getTime() === d.getTime(), new Date(Date.UTC(50, 12)).getUTCFullYear());
// > false true 1951
console.log(new Date(1.9).getTime(), new Date(1e20).toJSON());
// > 1 null
try { new Date(NaN).toISOString(); } catch (e) { console.log(e instanceof RangeError); }
// > true
const held: unknown = copy;
console.log(held instanceof Date, JSON.stringify([held, new Date(NaN)]));
// > true ["2000-03-01T01:15:16.120Z",null]
const after = d.setUTCMonth(-1, 0);
console.log(after === d.valueOf(), d.toISOString(), copy > d);
// > true 1999-11-30T01:15:16.120Z true
