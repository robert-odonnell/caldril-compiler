import { Calendar } from "./calendar.ts";
import { BinarySearchTree } from "./tree.ts";

type Slot = {
  id: number;
  band: string;
  room: string;
  start: number;
  end: number;
};

class Studio {
  private reservations = new BinarySearchTree<Slot>((a, b) =>
    a.start === b.start ? a.id - b.id : a.start - b.start,
  );
  private next = 1;
  private calendar(): Calendar {
    const result = new Calendar();
    this.reservations.inOrder((s) => result.book(s.room, s.start, s.end));
    return result;
  }
  place(
    band: string,
    rooms: string[],
    earliest: number,
    duration: number,
    limit: number,
  ): string {
    const calendar = this.calendar();
    for (let start = earliest; start + duration <= limit; start++) {
      const busy = calendar.rooms(start, start + duration);
      const room = rooms.find((r) => !busy.includes(r));
      if (room === undefined) continue;
      const slot = {
        id: this.next++,
        band,
        room,
        start,
        end: start + duration,
      };
      this.reservations.insert(slot);
      return `${band} booked ${room} ${start}-${slot.end} (#${slot.id})`;
    }
    return band + " waitlisted";
  }
  cancel(id: number): boolean {
    const target = this.reservations.toArray().find((s) => s.id === id);
    return target !== undefined && this.reservations.delete(target);
  }
  timetable(): void {
    for (const s of this.reservations.toArray())
      console.log(`${s.start}-${s.end} ${s.room}: ${s.band}`);
  }
}

const week = new Studio();

console.log(week.place("Keel", ["blue"], 9, 3, 15));
console.log(week.place("Björk", ["blue", "red"], 9, 4, 15));
console.log(week.place("Harbour", ["blue"], 10, 2, 15));
console.log(week.place("Silt", ["red", "blue"], 10, 3, 14));
week.timetable();
console.log("release #1 " + week.cancel(1));
console.log(week.place("Silt", ["red", "blue"], 10, 2, 14));
console.log(week.place("Oar", ["blue", "red"], 13, 2, 16));
week.timetable();
