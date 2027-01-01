import {
  addMonths,
  CalendarError,
  civilFromDays,
  dayOfYear,
  daysFromCivil,
  formatDate,
  formatDateTime,
  isLeapYear,
  isoWeek,
  makeDate,
  parseDate,
  parseDateTime,
  weekday,
  WEEKDAYS,
} from "./civil.ts";
import type { CivilDate } from "./civil.ts";
import { CronError, describeCron, parseCron } from "./cron.ts";
import { countFires, nextFire, nextFires, ScheduleError } from "./schedule.ts";

function pad2(value: number): string {
  return String(value).padStart(2, "0");
}

console.log("-- known dates");
const facts: readonly [string, string][] = [
  ["1970-01-01", "Thu"],
  ["2000-03-01", "Wed"],
  ["2024-02-29", "Thu"],
  ["1969-07-20", "Sun"],
  ["1900-01-01", "Mon"],
  ["0001-01-01", "Mon"],
  ["2021-01-03", "Sun"],
  ["2024-12-30", "Mon"],
  ["2038-01-19", "Tue"],
];
for (const [text, expected] of facts) {
  const date = parseDate(text);
  const name = WEEKDAYS[weekday(date)];
  const [isoYear, week, isoDay] = isoWeek(date);
  console.log(
    `${formatDate(date)} ${name} day ${String(daysFromCivil(date)).padStart(7)} of-year ${String(dayOfYear(date)).padStart(3)}` +
      ` ISO ${String(isoYear).padStart(4, "0")}-W${pad2(week)}-${isoDay} ${name === expected ? "ok" : "MISMATCH"}`,
  );
}

console.log("-- calendar arithmetic");
// Every 373rd day from year 1 to year 2400 converts to a date and back.
const firstDay = daysFromCivil(makeDate(1, 1, 1));
const lastDay = daysFromCivil(makeDate(2400, 12, 31));
let sampled = 0;
let roundTrips = 0;
for (let days = firstDay; days <= lastDay; days += 373) {
  sampled++;
  if (daysFromCivil(civilFromDays(days)) === days) {
    roundTrips++;
  }
}
console.log(`round trips: ${roundTrips} of ${sampled} sampled days between ${firstDay} and ${lastDay}`);

const leapYears: number[] = [];
for (let year = 1888; year <= 1912; year++) {
  if (isLeapYear(year)) {
    leapYears.push(year);
  }
}
console.log(`leap years 1888-1912: ${leapYears.join(" ")}; 2000 ${isLeapYear(2000)}, 2100 ${isLeapYear(2100)}`);
const span = (from: string, to: string): number => daysFromCivil(parseDate(to)) - daysFromCivil(parseDate(from));
console.log(
  `days: 2024 has ${span("2024-01-01", "2025-01-01")}, 1900 has ${span("1900-01-01", "1901-01-01")},` +
    ` 2000-2399 have ${span("2000-01-01", "2400-01-01")}`,
);

const shifts: readonly [string, number][] = [
  ["2024-01-31", 1],
  ["2023-01-31", 1],
  ["2024-11-30", 3],
  ["2024-03-31", -1],
  ["2024-05-31", -18],
  ["2023-12-15", 1],
];
const shifted = shifts.map(
  ([text, count]) => `${text} ${count < 0 ? "-" : "+"}${Math.abs(count)}m = ${formatDate(addMonths(parseDate(text), count))}`,
);
console.log(shifted.slice(0, 3).join("; "));
console.log(shifted.slice(3).join("; "));

const unlucky: string[] = [];
for (let month = 1; month <= 12; month++) {
  if (weekday(makeDate(2026, month, 13)) === 5) {
    unlucky.push(`${pad2(month)}-13`);
  }
}
console.log(`Friday the 13th in 2026: ${unlucky.join(" ")}`);

console.log("-- cron fields");
const described = ["*/15 9-17 * * MON-FRI", "5/20 0,12 1,15 jan-mar,DEC 7", "0 22 * * 5-7", "1-5/2 */6 */15 * *"];
for (const text of described) {
  console.log(`${text.padEnd(29)}=> ${describeCron(parseCron(text))}`);
}

console.log("-- next fire times");
function showFires(text: string, after: string, count: number): void {
  const expr = parseCron(text);
  const start = parseDateTime(after);
  const times = nextFires(expr, start, count);
  console.log(`"${text}" after ${formatDateTime(start)}`);
  for (let i = 0; i < times.length; i += 4) {
    console.log("  " + times.slice(i, i + 4).map(formatDateTime).join(", "));
  }
}
showFires("*/15 9-17 * * MON-FRI", "2024-03-01 17:20", 4);
showFires("*/20 * * * *", "2024-02-29 23:30", 3);
showFires("0 0 29 2 *", "2023-06-15 12:00", 3);
showFires("0 0 29 2 *", "2096-03-01 00:00", 2);
showFires("0 0 31 * *", "2024-01-31 00:00", 4);
showFires("59 23 31 DEC *", "2023-12-31 23:58", 2);
showFires("0 12 13 * FRI", "2026-03-14 00:00", 6);

const year2024: [CivilDate, CivilDate] = [makeDate(2024, 1, 1), makeDate(2024, 12, 31)];
const [noons, weekdays] = countFires(parseCron("0 12 * * MON-FRI"), year2024[0], year2024[1]);
console.log(`"0 12 * * MON-FRI" in 2024: ${noons} fires on ${weekdays} weekdays`);
const dayCount = (text: string): number => countFires(parseCron(text), year2024[0], year2024[1])[1];
const thirteenths = dayCount("0 12 13 * *");
const fridays = dayCount("0 12 * * FRI");
const either = dayCount("0 12 13 * FRI");
console.log(`"0 12 13 * FRI" in 2024: ${either} days = ${thirteenths} thirteenths + ${fridays} Fridays - ${thirteenths + fridays - either} on both`);
const [halfHours] = countFires(parseCron("*/30 8-9 1 */3 *"), year2024[0], year2024[1]);
console.log(`"*/30 8-9 1 */3 *" in 2024: ${halfHours} fires`);

console.log("-- errors");
const broken = [
  "61 * * * *",
  "0 0 0 * *",
  "0 0 * FOO *",
  "*/0 * * * *",
  "5/ * * * *",
  "0 0 10-5 * *",
  "0 0 1,,5 * *",
  "0 0 * JAN+MAR *",
  "0 0 * * MON-",
  "0 0 * *",
];
for (const text of broken) {
  try {
    console.log(`"${text}" parsed as ${describeCron(parseCron(text))}`);
  } catch (error) {
    if (!(error instanceof CronError)) {
      throw error;
    }
    console.log(`${`"${text}"`.padEnd(18)}${error.field} at column ${error.position}: ${error.detail}`);
  }
}
try {
  const never = nextFire(parseCron("0 0 30 2 *"), parseDateTime("2024-01-01 00:00"));
  console.log(`unexpected fire at ${formatDateTime(never)}`);
} catch (error) {
  if (!(error instanceof ScheduleError)) {
    throw error;
  }
  console.log(`${error.name}: ${error.message}`);
}
for (const text of ["2023-02-29", "2024-13-01", "2024-02-3x"]) {
  try {
    console.log(`parsed ${formatDate(parseDate(text))}`);
  } catch (error) {
    if (!(error instanceof CalendarError)) {
      throw error;
    }
    console.log(`${error.name} [${error.field}]: ${error.message}`);
  }
}
