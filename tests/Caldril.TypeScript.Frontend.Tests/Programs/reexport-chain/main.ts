// Profile 8.2 The two aliases preserve the original class.
import { Gauge } from "./origin.ts";
import { Instrument } from "./second.ts";
const first = new Instrument();
const same: Gauge = first;
same.value = 23;
console.log(first instanceof Gauge);
console.log(first.value);
