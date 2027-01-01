// Temporal, RoundTemporalInstant and ParseTemporalDurationString.
let before = new Temporal.Instant(-1n);
console.log(before.epochMilliseconds, before.toString());
console.log(before.round("microsecond").epochNanoseconds === 0n);
let span = Temporal.Duration.from("PT1.25H");
console.log(span.toString(), span.total("minutes"));
// > -1 1969-12-31T23:59:59.999999999Z
// > true
// > PT1H15M 75
