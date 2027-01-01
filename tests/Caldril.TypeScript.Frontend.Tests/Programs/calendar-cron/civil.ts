// A proleptic Gregorian calendar over day numbers counted from 1970-01-01 (day 0, a Thursday).

export interface CivilDate {
  readonly year: number;
  readonly month: number;
  readonly day: number;
}

export interface DateTime {
  readonly date: CivilDate;
  readonly hour: number;
  readonly minute: number;
}

export class CalendarError extends Error {
  readonly field: string;
  readonly text: string;

  constructor(field: string, text: string, message: string) {
    super(message);
    this.name = "CalendarError";
    this.field = field;
    this.text = text;
  }
}

export const WEEKDAYS: readonly string[] = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
const MONTH_LENGTHS: readonly number[] = [31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];
const DAYS_PER_ERA = 146097;

function floorDiv(a: number, b: number): number {
  return Math.floor(a / b);
}

function floorMod(a: number, b: number): number {
  return ((a % b) + b) % b;
}

export function isLeapYear(year: number): boolean {
  return floorMod(year, 4) === 0 && (floorMod(year, 100) !== 0 || floorMod(year, 400) === 0);
}

export function daysInMonth(year: number, month: number): number {
  if (month < 1 || month > 12) {
    throw new CalendarError("month", String(month), `month ${month} is outside 1-12`);
  }
  if (month === 2 && isLeapYear(year)) {
    return 29;
  }
  return MONTH_LENGTHS[month - 1];
}

export function makeDate(year: number, month: number, day: number): CivilDate {
  const length = daysInMonth(year, month);
  if (day < 1 || day > length) {
    throw new CalendarError("day", String(day), `day ${day} is outside 1-${length} for ${year}-${pad(month, 2)}`);
  }
  return { year, month, day };
}

export function daysFromCivil(date: CivilDate): number {
  // Years start in March, so the leap day is the last day of its year.
  const y = date.month <= 2 ? date.year - 1 : date.year;
  const era = floorDiv(y, 400);
  const yearOfEra = y - era * 400;
  const monthFromMarch = date.month > 2 ? date.month - 3 : date.month + 9;
  const dayOfYear = floorDiv(153 * monthFromMarch + 2, 5) + date.day - 1;
  const dayOfEra = yearOfEra * 365 + floorDiv(yearOfEra, 4) - floorDiv(yearOfEra, 100) + dayOfYear;
  return era * DAYS_PER_ERA + dayOfEra - 719468;
}

export function civilFromDays(days: number): CivilDate {
  const shifted = days + 719468;
  const era = floorDiv(shifted, DAYS_PER_ERA);
  const dayOfEra = shifted - era * DAYS_PER_ERA;
  const yearOfEra = floorDiv(
    dayOfEra - floorDiv(dayOfEra, 1460) + floorDiv(dayOfEra, 36524) - floorDiv(dayOfEra, 146096),
    365,
  );
  const dayOfYear = dayOfEra - (365 * yearOfEra + floorDiv(yearOfEra, 4) - floorDiv(yearOfEra, 100));
  const monthFromMarch = floorDiv(5 * dayOfYear + 2, 153);
  const day = dayOfYear - floorDiv(153 * monthFromMarch + 2, 5) + 1;
  const month = monthFromMarch < 10 ? monthFromMarch + 3 : monthFromMarch - 9;
  const year = yearOfEra + era * 400 + (month <= 2 ? 1 : 0);
  return { year, month, day };
}

/** 0 is Sunday, 6 is Saturday. */
export function weekdayOfDays(days: number): number {
  return floorMod(days + 4, 7);
}

export function weekday(date: CivilDate): number {
  return weekdayOfDays(daysFromCivil(date));
}

export function dayOfYear(date: CivilDate): number {
  return daysFromCivil(date) - daysFromCivil({ year: date.year, month: 1, day: 1 }) + 1;
}

/** ISO 8601 week date: [week-numbering year, week 1-53, weekday 1 (Monday) to 7 (Sunday)]. */
export function isoWeek(date: CivilDate): [number, number, number] {
  const days = daysFromCivil(date);
  const isoWeekday = floorMod(days + 3, 7) + 1;
  // The week belongs to the year that holds its Thursday.
  const thursday = civilFromDays(days - isoWeekday + 4);
  const week = floorDiv(dayOfYear(thursday) - 1, 7) + 1;
  return [thursday.year, week, isoWeekday];
}

/** Adds calendar months; a day past the end of the target month is clamped to its last day. */
export function addMonths(date: CivilDate, count: number): CivilDate {
  const index = date.year * 12 + (date.month - 1) + count;
  const year = floorDiv(index, 12);
  const month = floorMod(index, 12) + 1;
  return { year, month, day: Math.min(date.day, daysInMonth(year, month)) };
}

function pad(value: number, width: number): string {
  return String(value).padStart(width, "0");
}

export function formatDate(date: CivilDate): string {
  return `${pad(date.year, 4)}-${pad(date.month, 2)}-${pad(date.day, 2)}`;
}

export function formatDateTime(at: DateTime): string {
  return `${formatDate(at.date)} ${pad(at.hour, 2)}:${pad(at.minute, 2)} ${WEEKDAYS[weekday(at.date)]}`;
}

function parseDigits(field: string, text: string, whole: string): number {
  if (text.length === 0) {
    throw new CalendarError(field, whole, `'${whole}' has an empty ${field}`);
  }
  let value = 0;
  for (const c of text) {
    if (c < "0" || c > "9") {
      throw new CalendarError(field, whole, `'${whole}' has a ${field} that is not a number`);
    }
    value = value * 10 + ((c.codePointAt(0) ?? 48) - 48);
  }
  return value;
}

export function parseDate(text: string): CivilDate {
  const parts = text.split("-");
  if (parts.length !== 3) {
    throw new CalendarError("date", text, `'${text}' is not of the form YYYY-MM-DD`);
  }
  const [year, month, day] = parts;
  return makeDate(parseDigits("year", year, text), parseDigits("month", month, text), parseDigits("day", day, text));
}

export function parseDateTime(text: string): DateTime {
  const space = text.indexOf(" ");
  const colon = text.indexOf(":");
  if (space < 0 || colon < space) {
    throw new CalendarError("time", text, `'${text}' is not of the form YYYY-MM-DD HH:MM`);
  }
  const date = parseDate(text.slice(0, space));
  const hour = parseDigits("hour", text.slice(space + 1, colon), text);
  const minute = parseDigits("minute", text.slice(colon + 1), text);
  if (hour > 23 || minute > 59) {
    throw new CalendarError("time", text, `'${text}' has a time outside 00:00-23:59`);
  }
  return { date, hour, minute };
}
