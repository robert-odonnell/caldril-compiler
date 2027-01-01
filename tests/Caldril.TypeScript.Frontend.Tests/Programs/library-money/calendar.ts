export type Weekday = 1 | 2 | 3 | 4 | 5 | 6 | 7;
export type Unit = "day" | "week" | "month" | "year";

const DAY = 86_400_000;
const names = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"] as const;
export type MonthName = (typeof names)[number];

/** A day of the calendar, without a time or a zone. */
export class LocalDate {
  private constructor(readonly year: number, readonly month: number, readonly day: number) {}

  static of(year: number, month: number, day: number): LocalDate {
    if (month < 1 || month > 12 || day < 1 || day > LocalDate.daysIn(year, month)) throw new RangeError(`No such day: ${year}-${month}-${day}`);
    return new LocalDate(year, month, day);
  }

  static parse(text: string): LocalDate {
    const match = /^(\d{4})-(\d\d)-(\d\d)$/.exec(text);
    if (!match) throw new SyntaxError(`Not a date: ${text}`);
    const [, year, month, day] = match;
    return LocalDate.of(Number(year), Number(month), Number(day));
  }

  static fromEpochDay(day: number): LocalDate {
    const date = new Date(day * DAY);
    return new LocalDate(date.getUTCFullYear(), date.getUTCMonth() + 1, date.getUTCDate());
  }

  static isLeap(year: number): boolean {
    return (year % 4 === 0 && year % 100 !== 0) || year % 400 === 0;
  }

  static daysIn(year: number, month: number): number {
    return month === 2 ? (LocalDate.isLeap(year) ? 29 : 28) : [4, 6, 9, 11].includes(month) ? 30 : 31;
  }

  get epochDay(): number {
    return Date.UTC(this.year, this.month - 1, this.day) / DAY;
  }

  get weekday(): Weekday {
    return ((((this.epochDay + 3) % 7) + 7) % 7 + 1) as Weekday;
  }

  get monthName(): MonthName {
    return names[this.month - 1];
  }

  add(amount: number, unit: Unit = "day"): LocalDate {
    switch (unit) {
      case "day": return LocalDate.fromEpochDay(this.epochDay + amount);
      case "week": return this.add(amount * 7);
      case "year": return this.add(amount * 12, "month");
      case "month": {
        const months = this.year * 12 + this.month - 1 + amount;
        const [year, month] = [Math.floor(months / 12), (months % 12) + 1];
        return new LocalDate(year, month, Math.min(this.day, LocalDate.daysIn(year, month)));
      }
    }
  }

  with(fields: Partial<Pick<LocalDate, "year" | "month" | "day">>): LocalDate {
    const { year, month, day } = { year: this.year, month: this.month, day: this.day, ...fields };
    return LocalDate.of(year, month, day);
  }

  until(other: LocalDate): number {
    return other.epochDay - this.epochDay;
  }

  *to(end: LocalDate, step = 1, unit: Unit = "day"): Generator<LocalDate> {
    for (let i = 0, date: LocalDate = this; date.epochDay <= end.epochDay; date = this.add(++i * step, unit)) yield date;
  }

  format(pattern = "yyyy-MM-dd"): string {
    const parts: Record<string, string> = {
      yyyy: String(this.year).padStart(4, "0"),
      MMMM: this.monthName,
      MMM: this.monthName.slice(0, 3),
      MM: String(this.month).padStart(2, "0"),
      dd: String(this.day).padStart(2, "0"),
      d: String(this.day),
    };
    return pattern.replace(/yyyy|MMMM|MMM|MM|dd|d/g, (part) => parts[part]);
  }

  static compare(a: LocalDate, b: LocalDate): number {
    return a.epochDay - b.epochDay;
  }

  toString(): string {
    return this.format();
  }
}
