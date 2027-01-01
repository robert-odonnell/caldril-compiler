interface Link {
  to: string;
  fare: number;
}

export interface Journey {
  fare: number;
  via: string[];
}

export class Network {
  private stops = new Map<string, Link[]>();

  add(from: string, to: string, fare: number): void {
    if (fare < 0) throw new Error("negative fare");
    const links = this.stops.get(from) ?? [];
    links.push({ to, fare });
    this.stops.set(from, links);
    if (!this.stops.has(to)) this.stops.set(to, []);
  }

  cheapest(start: string, end: string): Journey | undefined {
    const pending = new Set(this.stops.keys());
    const fares = new Map<string, number>();
    const previous = new Map<string, string>();
    fares.set(start, 0);
    while (pending.size > 0) {
      let next: string | undefined;
      let lowest = Infinity;
      for (const stop of pending) {
        const price = fares.get(stop) ?? Infinity;
        if (price < lowest) {
          next = stop;
          lowest = price;
        }
      }
      if (next === undefined) break;
      if (next === end) {
        const via = [next];
        let stop = next;
        while (stop !== start) {
          const prior = previous.get(stop);
          if (prior === undefined) throw new Error("Broken route");
          stop = prior;
          via.push(stop);
        }
        return { fare: lowest, via: via.reverse() };
      }
      pending.delete(next);
      for (const { to, fare } of this.stops.get(next) ?? []) {
        const price = lowest + fare;
        if (price < (fares.get(to) ?? Infinity)) {
          fares.set(to, price);
          previous.set(to, next);
        }
      }
    }
    return undefined;
  }
}
