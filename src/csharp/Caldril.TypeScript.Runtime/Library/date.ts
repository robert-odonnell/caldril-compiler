// spec: 03-profile.html §5. A date is a class of its own around its UTC milliseconds, which are whole
// and within ±8640000000000000. Every number here is an integer that a number holds exactly.
import { isInteger } from "./math.ts";
import { RangeError } from "./errors.ts";

const dayMs = 86400000;

export class DateValue {
    readonly milliseconds: number;
    constructor(ms: number) {
        const value = checked(ms);
        if (value !== value) throw new RangeError("Invalid Date: use whole UTC epoch milliseconds within ±8640000000000000.");
        this.milliseconds = value;
    }
}

export function fromMilliseconds(ms: number): DateValue { return new DateValue(ms); }
export function fromIso(text: string): DateValue { return new DateValue(parse(text)); }
export function parse(text: string): number {
    const value = tryParse(text, false);
    // @caldril-difference TSD-063, @caldril-difference TSD-066
    if (value !== value) throw new RangeError("Invalid Date: use an ISO calendar date or a date-time with Z or ±HH:mm, such as 2000-01-01T00:00:00Z. A fraction of a second has exactly three digits, as in 00:00:00.500Z.");
    return value;
}
export function utc(y: number, m: number, d: number, h: number, min: number, s: number, ms: number): number {
    // @caldril-difference TSD-086. spec: TS-DATE-001(21). JavaScript reads the year 50 as 1950.
    if (y >= 0 && y <= 99) throw new RangeError("Date.UTC takes a year with its century, as 1950. For the first century use Date.parse(\"0050-01-01\").");
    const value = tryUtc(y, m, d, h, min, s, ms);
    // @caldril-difference TSD-063
    if (value !== value) throw new RangeError("Invalid Date.UTC component: use whole UTC fields with a zero-based month (0–11) and a valid day.");
    return value;
}

// NaN for a value that is no date. Adding 0 makes -0 the epoch's 0.
function checked(ms: number): number {
    return ms >= -8640000000000000 && ms <= 8640000000000000 && isInteger(ms) ? ms + 0 : NaN;
}

function within(x: number, low: number, high: number): boolean {
    return x >= low && x <= high && isInteger(x);
}

// The quotient of two integers, toward zero.
function over(a: number, b: number): number { return Math.trunc(a / b); }

function tryUtc(year: number, month: number, day: number, hour: number, minute: number, second: number, ms: number): number {
    if (!within(year, -271821, 275760) || !within(month, 0, 11) || !within(day, 1, 31) || !within(hour, 0, 23) ||
        !within(minute, 0, 59) || !within(second, 0, 59) || !within(ms, 0, 999)) return NaN;
    return instant(year, month + 1, day, hour, minute, second, ms, 0);
}

// The byte at an offset, or -1 after the end.
function byteAt(s: string, i: number): number { return i < s.byte_length() ? s.byte_at(i) : -1; }

// Missing or malformed digits give -1, outside every unsigned field.
function digits(s: string, from: number, count: number): number {
    let value = 0;
    for (let i = from; i < from + count; ++i) {
        const digit = byteAt(s, i) - 48;
        if (digit < 0 || digit > 9) return -1;
        value = value * 10 + digit;
    }
    return value;
}

// spec: TS-DATE-001(7). Read the two full UTC spellings produced by
// dateText. Comparing the result checks the weekday and suffix too.
function displayedDate(text: string): number {
    const comma = byteAt(text, 3) === 44;
    const year = comma ? 12 : 11;
    const day = digits(text, comma ? 5 : 8, 2);
    if (day < 1 || byteAt(text, year - 1) !== 32) return Infinity;
    const start = byteAt(text, year) === 45 ? year + 1 : year;
    const end = endDigits(text, start);
    if (end - start < 4 || end - start > 6 || byteAt(text, end) !== 32) return Infinity;
    const n = digits(text, start, end - start);
    const h = digits(text, end + 1, 2);
    const m = digits(text, end + 4, 2);
    const s = digits(text, end + 7, 2);
    const months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
    for (let i = 0; i < months.length; ++i) {
        const at = comma ? 8 : 4;
        const month = months[i];
        if (byteAt(text, at) !== byteAt(month, 0) || byteAt(text, at + 1) !== byteAt(month, 1) ||
            byteAt(text, at + 2) !== byteAt(month, 2)) continue;
        const time = instant(start === year ? n : -n, i + 1, day, h, m, s, 0, 0);
        if (dateText(time, comma ? "toUTCString" : "toString") === text) return time;
    }
    return Infinity;
}

function endDigits(text: string, start: number): number {
    let i = start;
    while (within(byteAt(text, i), 48, 57)) ++i;
    return i;
}

// The invariant numeric forms outside ISO put the year first or the
// month first. Unlike ISO, they require a real day of that month.
function numericDate(text: string): number {
    const end = text.byte_length();
    const a = endDigits(text, 0);
    const sep = byteAt(text, a);
    if (a < 1 || a > 4 || a === 3) return Infinity;
    if (sep !== 47 && sep !== 45 && sep !== 46 && sep !== 32) return Infinity;
    const b = endDigits(text, a + 1);
    const width = b - a - 1;
    if (width < 1 || width === 3 || width > 4) return Infinity;
    const first = digits(text, 0, a);
    const middle = digits(text, a + 1, width);
    if (width > 2 || byteAt(text, b) !== sep) return Infinity;
    const c = endDigits(text, b + 1);
    const count = c - b - 1;
    if (count < 1 || count > 4 || count === 3 || a === 4 && count > 2) return Infinity;
    const last = digits(text, b + 1, count);
    const value = a === 4 ? civilDate(first, middle, last) : civilDate(fullYear(last, count), first, middle);
    if (lowerByte(text, c) === 116 && (a !== 4 || sep !== 45)) return NaN;
    return withClock(text, c, value);
}

// The invariant calendar places two-digit years in 1950 through 2049.
function fullYear(year: number, width: number): number {
    return width === 4 ? year : year + (year < 50 ? 2000 : 1900);
}

function civilDate(year: number, month: number, day: number): number {
    if (year < 1 || year > 9999) return NaN;
    return instant(year, month, day, 0, 0, 0, 0, 0);
}

// spec: TS-DATE-001(7). The interpreter also accepts complete dates
// in the invariant calendar. A missing zone means UTC.
function space(c: number): boolean {
    return c === 32 || c >= 9 && c <= 13;
}

function spaces(text: string, at: number): number {
    while (space(byteAt(text, at))) ++at;
    return at;
}

function lowerByte(text: string, at: number): number {
    const c = byteAt(text, at);
    return c >= 65 && c <= 90 ? c + 32 : c;
}

function wordEnd(text: string, at: number): number {
    while (within(lowerByte(text, at), 97, 122)) ++at;
    return at;
}

function nameIndex(text: string, at: number, names: string[]): number {
    const length = wordEnd(text, at) - at;
    for (let i = 0; i < names.length; ++i) {
        const name = names[i];
        if (length !== 3 && length !== name.byte_length()) continue;
        let j = 0;
        while (j < length && lowerByte(text, at + j) === name.byte_at(j)) ++j;
        if (j === length) return i;
    }
    return -1;
}

function namedDate(text: string): number {
    const weekday = nameIndex(text, 0, ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"]);
    let at = 0;
    if (weekday >= 0) {
        at = wordEnd(text, at);
        if (byteAt(text, at) === 44) ++at;
        if (spaces(text, at) === at) return Infinity;
        at = spaces(text, at);
    }
    const dayFirst = endDigits(text, at) !== at;
    let leadingYear = -1;
    let day = 0;
    if (dayFirst) {
        const end = endDigits(text, at);
        if (end - at === 4) leadingYear = digits(text, at, 4);
        else if (end - at <= 2) day = digits(text, at, end - at);
        else return Infinity;
        at = separator(text, end);
        if (at === end) return Infinity;
    }
    const month = nameIndex(text, at, ["january", "february", "march", "april", "may", "june",
        "july", "august", "september", "october", "november", "december"]);
    if (month < 0) return Infinity;
    const afterMonth = wordEnd(text, at);
    at = separator(text, afterMonth);
    if (at === afterMonth && at !== text.byte_length()) return Infinity;
    if (!dayFirst || leadingYear >= 0) {
        const end = endDigits(text, at);
        if (end - at === 4 && leadingYear < 0) leadingYear = digits(text, at, 4);
        else if (end > at && end - at <= 2) day = digits(text, at, end - at);
        else if (leadingYear < 0) return Infinity;
        at = leadingYear >= 0 ? end : separator(text, end);
        if (!dayFirst && leadingYear >= 0 && at < text.byte_length()) {
            const next = separator(text, at);
            const stop = endDigits(text, next);
            if (stop > next && stop - next <= 2 && byteAt(text, stop) !== 58) {
                day = digits(text, next, stop - next);
                at = stop;
            }
        }
    }
    let midnight = 0;
    if (leadingYear >= 0) midnight = civilDate(leadingYear, month + 1, day);
    else if (at === text.byte_length()) return NaN;
    else {
        const end = endDigits(text, at);
        const width = end - at;
        if (width === 0 || width === 3 || width > 4) return Infinity;
        const year = fullYear(digits(text, at, width), width);
        midnight = civilDate(year, month + 1, day);
        at = end;
    }
    if (midnight !== midnight || weekday >= 0 && part(midnight, 7) !== weekday) return NaN;
    if (lowerByte(text, at) === 116) return NaN;
    return withClock(text, at, midnight);
}

function separator(text: string, at: number): number {
    const c = byteAt(text, at);
    return spaces(text, c === 44 || c === 45 || c === 47 ? at + 1 : at);
}

// Check the written day before applying the zone. An offset may
// move the instant across midnight or out of the host calendar.
function withClock(text: string, start: number, midnight: number): number {
    if (midnight !== midnight || midnight < -62135596800000) return NaN;
    const end = text.byte_length();
    if (start === end) return midnight;
    let i = spaces(text, start);
    if (lowerByte(text, i) === 122 && i + 1 === end) return midnight;
    const isoClock = i === start;
    if (isoClock) {
        if (lowerByte(text, i) !== 116) return Infinity;
        ++i;
    }
    if (i + 3 === end && lowerByte(text, i) === 103 && lowerByte(text, i + 1) === 109 && lowerByte(text, i + 2) === 116) return midnight;
    const colon = endDigits(text, i);
    if (colon === i || colon - i > 2) return Infinity;
    if (isoClock && (colon - i !== 2 || endDigits(text, colon + 1) !== colon + 3)) return NaN;
    let hour = digits(text, i, colon - i);
    const minutes = byteAt(text, colon) === 58;
    i = minutes ? endDigits(text, colon + 1) : colon;
    if (minutes && (i === colon + 1 || i > colon + 3)) return Infinity;
    const minute = minutes ? digits(text, colon + 1, i - colon - 1) : 0;
    let second = 0;
    let ms = 0;
    if (byteAt(text, i) === 58) {
        const stop = endDigits(text, i + 1);
        if (stop === i + 1 || stop > i + 3 || isoClock && stop !== i + 3) return Infinity;
        second = digits(text, i + 1, stop - i - 1);
        i = stop;
        if (byteAt(text, i) === 46) {
            const fraction = i + 1;
            i = endDigits(text, fraction);
            const count = i - fraction;
            if (count === 0 || count > 7) return Infinity;
            ms = count === 1 ? digits(text, fraction, 1) * 100 :
                count === 2 ? digits(text, fraction, 2) * 10 : digits(text, fraction, 3);
        }
    }
    i = spaces(text, i);
    const meridian = lowerByte(text, i);
    if ((meridian === 97 || meridian === 112) && lowerByte(text, i + 1) === 109) {
        if (hour > 12) return NaN;
        hour = hour % 12 + (meridian === 112 ? 12 : 0);
        i = spaces(text, i + 2);
    } else if (!minutes) return Infinity;
    if (hour > 23 || minute < 0 || minute > 59 || second < 0 || second > 59) return NaN;
    const zone = byteAt(text, i);
    let offset = 0;
    if (zone === 43 || zone === 45) {
        const h = digits(text, i + 1, 2);
        const colonZone = byteAt(text, i + 3) === 58;
        i += colonZone ? 4 : 3;
        const m = i === end && !colonZone ? 0 : digits(text, i, 2);
        if (h < 0 || m < 0) return Infinity;
        if (m > 59 || h * 60 + m > 840) return NaN;
        offset = (h * 60 + m) * (zone === 45 ? -1 : 1);
        if (i < end) i += 2;
    } else if (lowerByte(text, i) === 122) ++i;
    else if (lowerByte(text, i) === 103 && lowerByte(text, i + 1) === 109 && lowerByte(text, i + 2) === 116) i += 3;
    else if (lowerByte(text, i) === 117 && lowerByte(text, i + 1) === 116 && lowerByte(text, i + 2) === 99 && i + 3 === end) return NaN;
    if (i !== end) return Infinity;
    const time = midnight + ((hour * 60 + minute - offset) * 60 + second) * 1000 + ms;
    return time < -62135596800000 || time > 253402300799999 ? NaN : time;
}

export function parseCalendar(text: string): number {
    const value = tryParse(text, true);
    if (value !== Infinity) return value;
    const begin = spaces(text, 0);
    let end = text.byte_length();
    while (end > begin && space(byteAt(text, end - 1))) --end;
    if (begin !== 0 || end !== text.byte_length()) text = text.cut(begin, end);
    const numeric = numericDate(text);
    if (numeric !== Infinity) return numeric;
    const shown = displayedDate(text);
    if (shown !== Infinity) return shown;
    const named = namedDate(text);
    return named === Infinity ? NaN : named;
}

function tryParse(s: string, flexible: boolean): number {
    // Infinity cannot be a date. It tells the caller that parsing this
    // spelling needs the invariant calendar.
    const malformed = flexible ? Infinity : NaN;
    const end = s.byte_length();
    const sign = byteAt(s, 0);
    let i = 4;
    let y = 0;
    if (sign === 43 || sign === 45) {
        y = digits(s, 1, 6);
        if (y < 0) return malformed;
        if (sign === 45 && y === 0) return NaN;
        if (sign === 45) y = -y;
        i = 7;
    } else {
        y = digits(s, 0, 4);
        if (y < 0) return malformed;
    }
    let m = 1;
    let d = 1;
    if (byteAt(s, i) === 45) {
        m = digits(s, i + 1, 2);
        i += 3;
        if (byteAt(s, i) === 45) {
            d = digits(s, i + 1, 2);
            i += 3;
        }
    }
    if (m < 0 || d < 0) return malformed;
    if (i === end) return parsed(y, m, d, 0, 0, 0, 0, 0, flexible);
    if (byteAt(s, i) !== 84 || byteAt(s, i + 3) !== 58) return malformed;
    const h = digits(s, i + 1, 2);
    const min = digits(s, i + 4, 2);
    i += 6;
    let sec = 0;
    let ms = 0;
    if (byteAt(s, i) === 58) {
        sec = digits(s, i + 1, 2);
        i += 3;
        if (byteAt(s, i) === 46) {
            if (flexible) {
                ++i;
                const start = i;
                while (i < end && byteAt(s, i) >= 48 && byteAt(s, i) <= 57) ++i;
                if (i === start) return malformed;
                ms = i - start === 1 ? digits(s, start, 1) * 100 :
                    i - start === 2 ? digits(s, start, 2) * 10 : digits(s, start, 3);
            } else {
                ms = digits(s, i + 1, 3);
                i += 4;
            }
        }
    }
    if (h < 0 || min < 0 || sec < 0 || ms < 0) return malformed;
    const zone = byteAt(s, i);
    if (zone === 90 && i + 1 === end || flexible && i === end) return parsed(y, m, d, h, min, sec, ms, 0, flexible);
    const compact = flexible && i + 5 === end;
    if (zone !== 43 && zone !== 45 || !compact && (byteAt(s, i + 3) !== 58 || i + 6 !== end)) return malformed;
    const oh = digits(s, i + 1, 2);
    const om = digits(s, compact ? i + 3 : i + 4, 2);
    if (oh < 0 || om < 0) return malformed;
    if (oh > 23 || om > 59) return NaN;
    const offset = oh * 60 + om;
    return parsed(y, m, d, h, min, sec, ms, zone === 45 ? -offset : offset, flexible);
}

function parsed(y: number, m: number, d: number, h: number, min: number, sec: number, ms: number,
                offset: number, flexible: boolean): number {
    if (!flexible) return instant(y, m, d, h, min, sec, ms, offset);
    if (m < 1 || m > 12 || d < 1 || d > 31 || h < 0 || h > 24 || min < 0 || min > 59 ||
        sec < 0 || sec > 59 || ms < 0 || h === 24 && min + sec + ms !== 0) return NaN;
    return calendar(y, m - 1, d, h, min - offset, sec, ms, false);
}

// The milliseconds of a civil time, or NaN when a field is outside its range. A 400-year era
// starts in March, so the leap day is its last. 719468 is the distance in days from 0000-03-01 to
// the Unix epoch.
function instant(year: number, month: number, day: number, hour: number, minute: number, second: number, ms: number, offset: number): number {
    let last = 31;
    if (month === 2) last = year % 4 === 0 && (year % 100 !== 0 || year % 400 === 0) ? 29 : 28;
    else if (month === 4 || month === 6 || month === 9 || month === 11) last = 30;
    if (year < -271821 || year > 275760 || month < 1 || month > 12 || day < 1 || day > last ||
        hour < 0 || hour > 24 || minute < 0 || minute > 59 || second < 0 || second > 59 || ms < 0 ||
        hour === 24 && (minute !== 0 || second !== 0 || ms !== 0)) return NaN;
    const y = month < 3 ? year - 1 : year;
    const m = month < 3 ? month + 9 : month - 3;
    const era = Math.floor(y / 400);
    const r = y - era * 400;
    const days = era * 146097 + r * 365 + over(r, 4) - over(r, 100) + over(153 * m + 2, 5) + day - 1 - 719468;
    return checked(days * dayMs + ((hour * 60 + minute - offset) * 60 + second) * 1000 + ms);
}

// The parts of a checked instant: year, zero-based month, day, hours, minutes, seconds,
// milliseconds and day of the week.
function civil(value: number): number[] {
    // The remainder is exact, and adding 0 leaves no -0.
    let time = value % dayMs + 0;
    if (time < 0) time += dayMs;
    const days = (value - time) / dayMs;
    const z = days + 719468;
    const era = Math.floor(z / 146097);
    const r = z - era * 146097;
    const y = over(r - over(r, 1460) + over(r, 36524) - over(r, 146096), 365);
    const doy = r - (365 * y + over(y, 4) - over(y, 100));
    const m = over(5 * doy + 2, 153);
    return [
        y + era * 400 + (m >= 10 ? 1 : 0),
        m >= 10 ? m - 10 : m + 2,
        doy - over(153 * m + 2, 5) + 1,
        over(time, 3600000),
        over(time, 60000) % 60,
        over(time, 1000) % 60,
        time % 1000,
        ((days + 4) % 7 + 7) % 7,
    ];
}

export function part(ms: number, index: number): number { return civil(ms)[index]; }

function pad(x: number, width: number): string {
    let text = `${x}`;
    while (text.byte_length() < width) text = "0" + text;
    return text;
}

export function iso(ms: number): string {
    const p = civil(ms);
    const year = p[0] < 0 ? "-" + pad(-p[0], 6) : p[0] > 9999 ? "+" + pad(p[0], 6) : pad(p[0], 4);
    return `${year}-${pad(p[1] + 1, 2)}-${pad(p[2], 2)}T${pad(p[3], 2)}:${pad(p[4], 2)}:${pad(p[5], 2)}.${pad(p[6], 3)}Z`;
}

// The HIL uses the calendar with overflow. Work in whole days until the
// final clipping step so a month can cross a year in either direction.
export function calendar(year: number, month: number, day: number, hour: number, minute: number,
                         second: number, ms: number, shortYear: boolean): number {
    let y = Math.trunc(year);
    if (shortYear && y >= 0 && y <= 99) y += 1900;
    y += Math.floor(Math.trunc(month) / 12);
    if (y < -1000000 || y > 1000000) return NaN;
    const m = (Math.trunc(month) % 12 + 12) % 12;
    const starts = [0, 31, 59, 90, 120, 151, 181, 212, 243, 273, 304, 334];
    if (m !== m) return NaN;
    const leap = m >= 2 && y % 4 === 0 && (y % 100 !== 0 || y % 400 === 0);
    const days = 365 * (y - 1970) + Math.floor((y - 1969) / 4) - Math.floor((y - 1901) / 100) +
        Math.floor((y - 1601) / 400) + starts[m] + (leap ? 1 : 0) + Math.trunc(day) - 1;
    return checked(days * dayMs + Math.trunc(hour) * 3600000 + Math.trunc(minute) * 60000 +
        Math.trunc(second) * 1000 + Math.trunc(ms));
}

export function dateText(ms: number, kind: string): string {
    if (ms !== ms) return "Invalid Date";
    const p = civil(ms);
    const year = p[0] < 0 ? "-" + pad(-p[0], 4) : pad(p[0], 4);
    const clock = pad(p[3], 2) + ":" + pad(p[4], 2) + ":" + pad(p[5], 2);
    const day = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"][p[7]];
    const month = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"][p[1]];
    const date = pad(p[2], 2);
    const short = day + " " + month + " " + date + " " + year;
    const time = clock + " GMT+0000 (Coordinated Universal Time)";
    if (kind === "toUTCString") return day + ", " + date + " " + month + " " + year + " " + clock + " GMT";
    if (kind === "toDateString") return short;
    return kind === "toTimeString" ? time : short + " " + time;
}
