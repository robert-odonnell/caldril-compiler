class Ring<T> {
  private slots: T[] = [];
  private head = 0;
  readonly capacity: number;

  constructor(capacity: number) {
    if (!Number.isInteger(capacity) || capacity < 1) {
      throw new Error("capacity must be a positive integer");
    }
    this.capacity = capacity;
  }

  push(value: T): T | undefined {
    if (this.slots.length < this.capacity) {
      this.slots.push(value);
      return undefined;
    }
    const evicted = this.slots.splice(this.head, 1, value).at(0);
    this.head = (this.head + 1) % this.capacity;
    return evicted;
  }

  recent(): T[] {
    return [
      ...this.slots.slice(this.head),
      ...this.slots.slice(0, this.head),
    ];
  }

  clear(): void {
    this.slots.length = 0;
    this.head = 0;
  }
}

interface Sample {
  tick: number;
  reading: number;
}

function summarize(window: Ring<Sample>): string {
  const samples = window.recent();
  if (samples.length === 0) return "empty";
  let sum = 0;
  let peak = samples[0];
  for (const sample of samples) {
    sum += sample.reading;
    if (sample.reading > peak.reading) {
      peak = sample;
    }
  }
  const mean = (sum / samples.length).toFixed(1);
  return `${samples[0].tick}..${samples[samples.length - 1].tick} mean ${mean}, peak ${peak.reading}@${peak.tick}`;
}

const readings = new Ring<Sample>(3);
const input = [12, 9, 15, 13, 20, 8, 11];
console.log(summarize(readings));

for (let tick = 0; tick < input.length; tick++) {
  const old = readings.push({ tick, reading: input[tick] });
  console.log(`tick ${tick}, removed ${old?.reading ?? "none"}`);
  console.log(summarize(readings));
}

const saved = readings.recent();
readings.clear();
console.log(`after reset: ${summarize(readings)}`);
console.log(`saved: ${saved.map(sample => sample.reading).join("/")}`);

const lastStatus = new Ring<string>(1);
for (const status of ["ready", "busy", "idle"]) {
  console.log(`status ${status} replaces ${lastStatus.push(status) ?? "none"}`);
}

try {
  new Ring<number>(0);
} catch (error) {
  if (!(error instanceof Error)) throw error;
  console.log(error.message);
}
