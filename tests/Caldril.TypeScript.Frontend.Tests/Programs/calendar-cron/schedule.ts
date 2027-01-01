import { addMonths, civilFromDays, daysFromCivil, weekdayOfDays } from "./civil.ts";
import type { CivilDate, DateTime } from "./civil.ts";
import { matchesDay } from "./cron.ts";
import type { CronExpr } from "./cron.ts";

export class ScheduleError extends Error {
  readonly expression: string;
  readonly searchedDays: number;

  constructor(expression: string, searchedDays: number) {
    super(`'${expression}' does not fire within ${searchedDays} days`);
    this.name = "ScheduleError";
    this.expression = expression;
    this.searchedDays = searchedDays;
  }
}

/** Long enough to reach the next leap day from anywhere, century years included. */
const HORIZON_DAYS = 8 * 366;

/** The first minute of the day, at or after `from`, that the hour and minute fields accept. */
function firstMinuteFrom(expr: CronExpr, from: number): number | undefined {
  const minutes = expr.minute.sorted();
  for (let hour = Math.floor(from / 60); hour < 24; hour++) {
    if (!expr.hour.has(hour)) {
      continue;
    }
    for (const minute of minutes) {
      if (hour * 60 + minute >= from) {
        return hour * 60 + minute;
      }
    }
  }
  return undefined;
}

/**
 * The first fire time strictly after `after`. The search steps over whole months and whole days
 * that cannot match, so a yearly schedule costs a few dozen steps, not half a million minutes.
 */
export function nextFire(expr: CronExpr, after: DateTime): DateTime {
  let days = daysFromCivil(after.date);
  let from = after.hour * 60 + after.minute + 1;
  const limit = days + HORIZON_DAYS;
  while (days <= limit) {
    const date = civilFromDays(days);
    if (!expr.month.has(date.month)) {
      days = daysFromCivil(addMonths({ year: date.year, month: date.month, day: 1 }, 1));
      from = 0;
      continue;
    }
    if (matchesDay(expr, date, weekdayOfDays(days))) {
      const found = firstMinuteFrom(expr, from);
      if (found !== undefined) {
        return { date, hour: Math.floor(found / 60), minute: found % 60 };
      }
    }
    days++;
    from = 0;
  }
  throw new ScheduleError(expr.source, HORIZON_DAYS);
}

export function nextFires(expr: CronExpr, after: DateTime, count: number): DateTime[] {
  const fires: DateTime[] = [];
  let cursor = after;
  for (let i = 0; i < count; i++) {
    cursor = nextFire(expr, cursor);
    fires.push(cursor);
  }
  return fires;
}

/** [fire times, days with at least one fire] from `first` to `last`, both included. */
export function countFires(expr: CronExpr, first: CivilDate, last: CivilDate): [number, number] {
  let matchingDays = 0;
  const end = daysFromCivil(last);
  for (let days = daysFromCivil(first); days <= end; days++) {
    const date = civilFromDays(days);
    if (expr.month.has(date.month) && matchesDay(expr, date, weekdayOfDays(days))) {
      matchingDays++;
    }
  }
  return [matchingDays * expr.hour.size * expr.minute.size, matchingDays];
}
