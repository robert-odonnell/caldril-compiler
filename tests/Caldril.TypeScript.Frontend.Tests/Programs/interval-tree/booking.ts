import { IntervalNotFoundError } from "./interval.ts";
import type { Entry, Interval } from "./interval.ts";
import { gapsWithin, IntervalTree } from "./tree.ts";

export interface Meeting {
  readonly title: string;
  readonly people: number;
}

export class BookingError extends Error {
  constructor(message: string) {
    super(message);
    this.name = "BookingError";
  }
}

export function formatTime(minute: number): string {
  return `${String(Math.floor(minute / 60)).padStart(2, "0")}:${String(minute % 60).padStart(2, "0")}`;
}

/** A meeting occupies the closed minutes [start, end - 1], and is shown as start-end. */
export function formatSpan(interval: Interval): string {
  return `${formatTime(interval.low)}-${formatTime(interval.high + 1)}`;
}

/** Reads "HH:MM" as a minute of the day. */
export function parseTime(text: string): number {
  const digits: number[] = [];
  for (const char of text) {
    const code = char.codePointAt(0) ?? 0;
    if (code >= 48 && code <= 57) {
      digits.push(code - 48);
    }
  }
  if (text.length === 5 && text.charAt(2) === ":" && digits.length === 4) {
    const hours = digits[0] * 10 + digits[1];
    const minutes = digits[2] * 10 + digits[3];
    if (hours < 24 && minutes < 60) {
      return hours * 60 + minutes;
    }
  }
  throw new BookingError(`'${text}' is not a time of day`);
}

interface Room {
  readonly name: string;
  readonly seats: number;
  readonly calendar: IntervalTree<Meeting>;
}

/** Rooms booked by the minute between an opening and a closing time. */
export class Scheduler {
  private readonly rooms = new Map<string, Room>();
  private readonly open: number;
  private readonly close: number;

  constructor(open: string, close: string) {
    this.open = parseTime(open);
    this.close = parseTime(close);
  }

  addRoom(name: string, seats: number): void {
    this.rooms.set(name, { name, seats, calendar: new IntervalTree<Meeting>() });
  }

  private room(name: string): Room {
    const room = this.rooms.get(name);
    if (room === undefined) {
      throw new BookingError(`there is no room called ${name}`);
    }
    return room;
  }

  private slot(start: string, end: string): Interval {
    const low = parseTime(start);
    const high = parseTime(end) - 1;
    if (high < low) {
      throw new BookingError(`a meeting from ${start} to ${end} has no length`);
    }
    if (low < this.open || high >= this.close) {
      throw new BookingError(`${start}-${end} is outside opening hours ${formatTime(this.open)}-${formatTime(this.close)}`);
    }
    return { low, high };
  }

  book(roomName: string, start: string, end: string, meeting: Meeting): Entry<Meeting> {
    const room = this.room(roomName);
    const slot = this.slot(start, end);
    if (meeting.people > room.seats) {
      throw new BookingError(`${meeting.title} needs ${meeting.people} seats, ${room.name} has ${room.seats}`);
    }
    const blocker = room.calendar.firstConflict(slot.low, slot.high);
    if (blocker !== undefined) {
      const clash = `${blocker.payload.title} (${formatSpan(blocker)})`;
      throw new BookingError(`${meeting.title} in ${room.name} clashes with ${clash}`);
    }
    return room.calendar.insert(slot.low, slot.high, meeting);
  }

  cancel(roomName: string, start: string, end: string, title: string): Meeting {
    const slot = this.slot(start, end);
    try {
      return this.room(roomName).calendar.remove(slot.low, slot.high, (meeting) => meeting.title === title).payload;
    } catch (error) {
      if (error instanceof IntervalNotFoundError) {
        throw new BookingError(`${title} is not booked in ${roomName} at ${start}-${end}`);
      }
      throw error;
    }
  }

  /** Free stretches of at least `minimum` minutes within opening hours. */
  freeGaps(roomName: string, minimum: number): Interval[] {
    const booked: Interval[] = [...this.room(roomName).calendar.overlapping(this.open, this.close - 1)];
    return gapsWithin(this.open, this.close - 1, booked).filter((gap) => gap.high - gap.low + 1 >= minimum);
  }

  /** What is going on in each room at one moment: a stabbing query per room. */
  happeningAt(time: string): string {
    const minute = parseTime(time);
    const rooms = [...this.rooms.values()].map((room) => {
      const running = room.calendar.stab(minute).map((entry) => `${entry.payload.title} until ${formatTime(entry.high + 1)}`);
      return `${room.name} ${running.length === 0 ? "free" : running.join(", ")}`;
    });
    return rooms.join("; ");
  }

  bookedMinutes(roomName: string): number {
    return this.room(roomName).calendar.toArray().reduce((sum, entry) => sum + entry.high - entry.low + 1, 0);
  }
}
