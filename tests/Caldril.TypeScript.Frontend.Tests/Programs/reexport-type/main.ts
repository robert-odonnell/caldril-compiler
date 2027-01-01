// Profile 8.2 The forwarded type retains its readonly read slot.
import type { Reading } from "./public.ts";
class Meter implements Reading {
  readonly value = 17;
  readonly sample: number | null = null;
  read(): number { return this.value + 1; }
}
function report(meter: Reading): void {
  console.log(meter.value);
  console.log(meter.read());
  // The forwarded field keeps null as its own absent value.
  console.log(meter.sample === null);
}
report(new Meter());
