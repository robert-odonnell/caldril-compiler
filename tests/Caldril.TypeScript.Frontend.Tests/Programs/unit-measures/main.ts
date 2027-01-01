import {
  acceleration,
  add,
  area,
  compare,
  distance,
  force,
  kineticEnergy,
  largest,
  power,
  ratio,
  scale,
  speed,
  subtract,
  sum,
  timeToCover,
  work,
} from "./quantity.ts";
import type { Duration, Length, Mass } from "./quantity.ts";
import * as u from "./units.ts";

console.log("-- conversions");
console.log("26.2 mi = " + u.format(u.of(26.2, u.mile), u.kilometre, 3));
console.log("5 ft 11 in = " + u.format(add(u.of(5, u.foot), u.of(11, u.inch)), u.centimetre, 1));
console.log("100 km/h = " + u.format(u.of(100, u.kilometrePerHour), u.milePerHour, 2) + " = " + u.format(u.of(100, u.kilometrePerHour), u.metrePerSecond, 3));
console.log("154 lb = " + u.format(u.of(154, u.pound), u.kilogram, 2));
console.log("2.5 ha = " + u.format(u.of(2.5, u.hectare), u.squareMetre, 0));
console.log("1 kWh = " + u.format(u.of(1, u.kilowattHour), u.kilojoule, 0));
console.log("90 min = " + String(u.convert(90, u.minute, u.hour)) + " h");

console.log("-- temperatures have an offset");
for (const c of [-40, 0, 37, 100]) {
  const t = u.of(c, u.celsius);
  console.log(String(c).padStart(4) + " C = " + u.format(t, u.fahrenheit, 1) + " = " + u.format(t, u.kelvin, 2));
}
console.log("98.6 F = " + u.format(u.of(98.6, u.fahrenheit), u.celsius, 1));

console.log("-- a run");
const laps: Length[] = [u.of(400, u.metre), u.of(0.25, u.mile), u.of(1, u.kilometre), u.of(1312, u.foot)];
const times: Duration[] = [u.of(92, u.second), u.of(1.6, u.minute), u.of(4.25, u.minute), u.of(95, u.second)];
const total = sum(laps);
const elapsed = sum(times);
console.log("distance " + u.format(total, u.metre, 1) + " in " + u.format(elapsed, u.minute, 2));
const pace = speed(total, elapsed);
console.log("average " + u.format(pace, u.kilometrePerHour, 2) + ", " + u.format(pace, u.metrePerSecond, 3));
laps.forEach((lap, index) => {
  const lapSpeed = speed(lap, times[index]);
  console.log(
    "  lap " + String(index + 1) + ": " + u.formatBest(lap, [u.metre, u.kilometre], 2).padStart(10) + " at " +
      u.format(lapSpeed, u.kilometrePerHour, 2) + (compare(lapSpeed, pace) > 0 ? " (above average)" : ""),
  );
});
console.log("longest lap " + u.format(largest(laps), u.metre, 1) + ", " + ratio(largest(laps), total).toFixed(3) + " of the total");
console.log("a marathon at this pace: " + u.format(timeToCover(u.of(42.195, u.kilometre), pace), u.hour, 2));
console.log("in ten more minutes: " + u.format(distance(pace, u.of(10, u.minute)), u.kilometre, 3));
console.log("short of 5 km by " + u.format(subtract(u.of(5, u.kilometre), total), u.metre, 1));

console.log("-- a car");
const mass: Mass = u.of(1.4, u.tonne);
const topSpeed = u.of(100, u.kilometrePerHour);
const sprint = u.of(8.5, u.second);
const a = acceleration(topSpeed, sprint);
const push = force(mass, a);
const runway = scale(distance(topSpeed, sprint), 0.5);
console.log("acceleration " + a.toFixed(3) + " m/s2, force " + u.format(push, u.newton, 0));
console.log("distance covered " + u.format(runway, u.metre, 1));
const energy = kineticEnergy(mass, topSpeed);
console.log("kinetic energy " + u.format(energy, u.kilojoule, 1) + ", work done " + u.format(work(push, runway), u.kilojoule, 1));
console.log("mean power " + u.format(power(energy, sprint), u.kilowatt, 1));
console.log("footprint " + u.format(area(u.of(4.4, u.metre), u.of(180, u.centimetre)), u.squareMetre, 2));

console.log("-- best unit");
for (const metres of [0.004, 0.35, 12, 1850, 42195]) {
  console.log(String(metres).padStart(7) + " m -> " + u.formatBest(u.of(metres, u.metre), [u.centimetre, u.metre, u.kilometre], 2));
}

console.log("-- parsing");
const lengths = [u.metre, u.kilometre, u.centimetre, u.mile, u.foot, u.inch];
for (const text of ["12.5 km", "  3   ft ", "6 in", "-2 m", "12km", "abc m", "5 kg", "1 2 3", "1e3 m"]) {
  try {
    console.log("'" + text + "' = " + u.format(u.parse(text, lengths), u.metre, 3));
  } catch (error) {
    if (error instanceof u.ParseError) {
      console.log("'" + text + "': " + error.message);
    } else {
      throw error;
    }
  }
}
for (const attempt of [() => speed(total, u.of(0, u.second)), () => u.of(1 / 0, u.metre), () => ratio(total, u.of(0, u.metre))]) {
  try {
    attempt();
  } catch (error) {
    console.log("refused: " + (error instanceof RangeError ? error.message : "?"));
  }
}
