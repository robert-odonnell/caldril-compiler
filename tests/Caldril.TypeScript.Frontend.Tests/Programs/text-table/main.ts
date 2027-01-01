import { Table, wrap } from "./table.ts";

interface Planet {
  name: string;
  distanceAu: number;
  moons: number;
  radiusKm: number;
  note: string;
}

const planets: Planet[] = [
  { name: "Mercury", distanceAu: 0.39, moons: 0, radiusKm: 2439.7, note: "Smallest planet and closest to the Sun" },
  { name: "Venus", distanceAu: 0.72, moons: 0, radiusKm: 6051.8, note: "Hottest surface" },
  { name: "Earth", distanceAu: 1, moons: 1, radiusKm: 6371, note: "Home" },
  { name: "Mars", distanceAu: 1.52, moons: 2, radiusKm: 3389.5, note: "Has the tallest volcano in the solar system, Olympus Mons" },
  { name: "Jupiter", distanceAu: 5.2, moons: 95, radiusKm: 69911, note: "Largest planet" },
  { name: "Saturn", distanceAu: 9.54, moons: 146, radiusKm: 58232, note: "Famous rings made mostly of ice" },
];

function round(value: number, places: number): string {
  const factor = Math.pow(10, places);
  return String(Math.round(value * factor) / factor);
}

const table = new Table<Planet>([
  { title: "#", align: "right", value: (p) => String(planets.indexOf(p) + 1) },
  { title: "Planet", value: (p) => p.name },
  { title: "AU", align: "right", value: (p) => round(p.distanceAu, 2) },
  { title: "Moons", align: "center", value: (p) => String(p.moons) },
  { title: "Radius (Earths)", align: "right", value: (p) => round(p.radiusKm / 6371, 3) },
  { title: "Notes", maxWidth: 24, value: (p) => p.note },
]);
for (const planet of planets) {
  table.add(planet);
}
console.log(table.render());

const totalMoons = planets.reduce((sum, p) => sum + p.moons, 0);
const summary = new Table<{ label: string; value: string }>([
  { title: "Statistic", value: (r) => r.label },
  { title: "Value", align: "right", value: (r) => r.value },
]);
summary
  .add({ label: "planets", value: String(planets.length) })
  .add({ label: "moons", value: String(totalMoons) })
  .add({ label: "mean distance (AU)", value: round(planets.reduce((s, p) => s + p.distanceAu, 0) / planets.length, 4) });
console.log(summary.render());

for (const width of [10, 6]) {
  console.log(`wrap at ${width}:`);
  for (const line of wrap("the quick brown fox jumps over the extraordinarily lazy dog", width)) {
    console.log(`|${line.padEnd(width)}|`);
  }
}
