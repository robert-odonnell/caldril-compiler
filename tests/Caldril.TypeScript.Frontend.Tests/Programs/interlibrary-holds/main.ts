import { LinkedList } from "./list.ts";
import { Library, type Catalogued } from "./library.ts";

interface Copy extends Catalogued {
  work: string;
  branch: string;
}

interface Hold {
  reader: string;
  branch: string;
}

class Consortium<T extends Copy> {
  private library = new Library<T>();
  private copies: T[] = [];
  private holds = new Map<string, LinkedList<Hold>>();
  private borrowers = new Map<string, string>();
  add(copy: T): void {
    this.library.add(copy);
    this.copies.push(copy);
  }
  request(work: string, reader: string, branch: string, day: number): void {
    const queue = this.holds.get(work) ?? new LinkedList<Hold>();
    const waiting = queue.find((h) => h.reader === reader);
    if (waiting !== undefined) {
      console.log(reader + " already waiting");
      return;
    }
    queue.append({ reader, branch });
    this.holds.set(work, queue);
    this.dispatch(work, day);
  }
  cancel(work: string, reader: string): void {
    console.log(
      `${reader} cancelled ${this.holds.get(work)?.remove((h) => h.reader === reader) ?? 0} hold`,
    );
  }
  returnCopy(code: string, day: number): void {
    const copy = this.copies.find((c) => c.code === code);
    if (copy === undefined || !this.library.checkIn(code))
      throw new Error("not on loan " + code);
    console.log("returned " + code + " by " + this.borrowers.get(code));
    this.borrowers.delete(code);
    this.dispatch(copy.work, day);
  }
  private dispatch(work: string, day: number): void {
    const queue = this.holds.get(work);
    if (queue === undefined) return;
    while (!queue.isEmpty()) {
      const available = this.copies.filter(
        (c) => c.work === work && !this.borrowers.has(c.code),
      );
      if (available.length === 0) break;
      const hold = queue.removeFirst()!;
      const copy =
        available.find((c) => c.branch === hold.branch) ?? available[0];
      const transit = copy.branch === hold.branch ? 0 : 2;
      const status = this.library.lend(
        copy.code,
        hold.reader,
        day + 7 + transit,
      );
      this.borrowers.set(copy.code, hold.reader);
      console.log(`${hold.reader}: ${copy.code} via ${copy.branch}, ${status}`);
    }
    console.log(
      work +
        " queue: [" +
        queue
          .toArray()
          .map((h) => h.reader)
          .join(",") +
        "]",
    );
  }
  report(day: number): void {
    console.log("overdue day " + day);
    for (const notice of this.library.overdue(day)) console.log(notice);
  }
}

const network = new Consortium<Copy>();

network.add({
  code: "R1",
  title: "Tide Atlas",
  work: "atlas",
  branch: "south",
});
network.add({
  code: "R2",
  title: "Tide Atlas",
  work: "atlas",
  branch: "north",
});
network.add({ code: "S1", title: "Songs", work: "songs", branch: "north" });
network.request("atlas", "Mira", "north", 1);
network.request("atlas", "Ada", "north", 2);
network.request("atlas", "Bo", "south", 3);
network.request("atlas", "Bo", "north", 4);
network.request("atlas", "Kim", "north", 4);
network.cancel("atlas", "Bo");
network.request("songs", "Yan", "south", 5);
network.report(12);
network.returnCopy("R1", 13);
network.report(16);
