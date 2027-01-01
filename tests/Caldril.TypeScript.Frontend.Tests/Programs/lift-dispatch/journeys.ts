export interface Stop {
  floor: number;
  off: string[];
  on: string[];
  next: number;
}

interface Passage {
  called: number;
  boarded?: number;
  arrived?: number;
  car: string;
}

export class Journeys {
  private passengers = new Map<string, Passage>();
  private loads = new Map<string, number>();
  private peak = new Map<string, number>();
  call(name: string, tick: number, car: string): void {
    if (this.passengers.has(name)) throw new Error("duplicate rider " + name);
    this.passengers.set(name, { called: tick, car });
  }
  stop(car: string, tick: number, stop: Stop): void {
    let load = this.loads.get(car) ?? 0;
    for (const name of stop.off) {
      const record = this.passengers.get(name);
      if (
        record === undefined ||
        record.car !== car ||
        record.boarded === undefined ||
        record.arrived !== undefined
      )
        throw new Error("unexpected exit " + name);
      record.arrived = tick;
      load--;
    }
    for (const name of stop.on) {
      const record = this.passengers.get(name);
      if (
        record === undefined ||
        record.car !== car ||
        record.boarded !== undefined
      )
        throw new Error("unexpected pickup " + name);
      record.boarded = tick;
      load++;
    }
    this.loads.set(car, load);
    this.peak.set(car, Math.max(this.peak.get(car) ?? 0, load));
  }
  report(): void {
    let totalWait = 0,
      riding = 0;
    let longest: string | undefined,
      maxWait = -1;
    for (const [name, ride] of this.passengers) {
      if (ride.boarded === undefined || ride.arrived === undefined)
        throw new Error("incomplete trip " + name);
      const wait = ride.boarded - ride.called;
      if (wait > maxWait) {
        longest = name;
        maxWait = wait;
      }
      totalWait += wait;
      riding += ride.arrived - ride.boarded;
    }
    console.log(
      `total wait ${totalWait}, riding ${riding}, longest wait ${longest ?? "-"} (${maxWait})`,
    );
    for (const [id, peak] of this.peak)
      console.log(
        `car ${id} peak load ${peak}, final load ${this.loads.get(id)}`,
      );
  }
}
