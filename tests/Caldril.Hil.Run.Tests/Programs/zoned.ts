// Temporal, AddZonedDateTime and Temporal.ZonedDateTime.prototype.hoursInDay.
const start = Temporal.ZonedDateTime.from("2023-03-12T00:00[America/New_York]");
console.log(start.hoursInDay, start.add({ days: 1 }).hour, start.add({ hours: 24 }).hour);
console.log(start.withTimeZone("+04:00").toInstant().equals(start.toInstant()));
// > 23 0 1
// > true
