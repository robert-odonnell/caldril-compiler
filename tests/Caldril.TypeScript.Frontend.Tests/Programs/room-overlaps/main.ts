interface Booking {
  room: string;
  start: number;
  end: number;
}

class Branch {
  booking: Booking;
  latest: number;
  left: Branch | undefined;
  right: Branch | undefined;

  constructor(booking: Booking) {
    this.booking = booking;
    this.latest = booking.end;
  }

  insert(booking: Booking): void {
    this.latest = Math.max(this.latest, booking.end);
    if (booking.start < this.booking.start) {
      if (this.left === undefined) {
        this.left = new Branch(booking);
      } else {
        this.left.insert(booking);
      }
    } else if (this.right === undefined) {
      this.right = new Branch(booking);
    } else {
      this.right.insert(booking);
    }
  }

  overlapping(start: number, end: number, hits: Booking[]): void {
    if (this.latest <= start) return;
    this.left?.overlapping(start, end, hits);
    if (this.booking.start >= end) return;
    if (this.booking.end > start) {
      hits.push(this.booking);
    }
    this.right?.overlapping(start, end, hits);
  }
}

class Calendar {
  private root: Branch | undefined;

  book(room: string, start: number, end: number): void {
    if (start >= end) throw new Error("booking needs a positive duration");
    const entry = { room, start, end };
    if (this.root === undefined) {
      this.root = new Branch(entry);
    } else {
      this.root.insert(entry);
    }
  }

  rooms(start: number, end: number): string[] {
    const hits: Booking[] = [];
    if (start < end) this.root?.overlapping(start, end, hits);
    return [...new Set(hits.map(hit => hit.room))];
  }
}

const calendar = new Calendar();
calendar.book("oak", 10, 12);
calendar.book("ash", 8, 11);
calendar.book("elm", 14, 18);
calendar.book("oak", 15, 16);
calendar.book("fir", 10, 14);
calendar.book("ash", 18, 20);

for (let hour = 7; hour <= 20; hour++) {
  const occupied = calendar.rooms(hour, hour + 1);
  console.log(`${hour}: ${occupied.length} [${occupied.join(",")}]`);
}

const intervals: [number, number][] = [[8, 20], [12, 14], [16, 18], [10, 10]];
for (const [start, end] of intervals) {
  console.log(`window ${start}-${end}: [${calendar.rooms(start, end).join(",")}]`);
}

try {
  calendar.book("elm", 16, 15);
} catch (error) {
  if (!(error instanceof Error)) throw error;
  console.log(error.message);
}
