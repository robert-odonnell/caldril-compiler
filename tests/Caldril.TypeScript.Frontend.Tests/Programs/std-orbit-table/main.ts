import { bearing, degrees, length, radians, sexagesimal } from "./angles.ts";
import { extremes, period, positionAt, radiusProfile, solveKepler, speed, trueAnomaly } from "./kepler.ts";
import type { Orbit } from "./kepler.ts";

const ORBITS: readonly Orbit[] = [
  { name: "Mercury", semiMajorAxis: 0.387098, eccentricity: 0.20563, perihelion: 77.4578, meanLongitude: 252.2503 },
  { name: "Venus", semiMajorAxis: 0.723332, eccentricity: 0.006772, perihelion: 131.6025, meanLongitude: 181.9791 },
  { name: "Earth", semiMajorAxis: 1.000003, eccentricity: 0.016709, perihelion: 102.9377, meanLongitude: 100.4646 },
  { name: "Mars", semiMajorAxis: 1.523679, eccentricity: 0.0934, perihelion: 336.0563, meanLongitude: 355.4333 },
  { name: "Jupiter", semiMajorAxis: 5.2044, eccentricity: 0.0489, perihelion: 14.7285, meanLongitude: 34.3515 },
  { name: "Halley", semiMajorAxis: 17.834, eccentricity: 0.96714, perihelion: 169.75, meanLongitude: 207.9 },
];

console.log("-- Kepler's equation");
for (const [m, e] of [[30, 0.1], [90, 0.5], [200, 0.2], [5, 0.9], [355, 0.9], [180, 0.99], [0, 0.3]] as const) {
  const solution = solveKepler(radians(m), e, 1e-12);
  const residual = solution.eccentricAnomaly - e * Math.sin(solution.eccentricAnomaly) - radians(m);
  console.log(
    "M=" + String(m).padStart(3) + " e=" + e.toFixed(2) + "  E=" + degrees(solution.eccentricAnomaly).toFixed(6).padStart(10) +
      "  true anomaly " + degrees(trueAnomaly(solution.eccentricAnomaly, e)).toFixed(4).padStart(8) +
      "  iterations " + String(solution.iterations) + "  residual below 1e-12: " + String((residual < 0 ? -residual : residual) < 1e-12),
  );
}

console.log("-- periods and distances");
for (const orbit of ORBITS) {
  const years = period(orbit);
  const profile = extremes(radiusProfile(orbit, 360));
  const perihelion = orbit.semiMajorAxis * (1 - orbit.eccentricity);
  console.log(
    orbit.name.padEnd(8) + years.toFixed(3).padStart(8) + " y  r " + profile.min.toFixed(4) + ".." + profile.max.toFixed(4) +
      " au, mean over time " + profile.mean.toFixed(4) + ", speed at perihelion " + speed(orbit, perihelion).toFixed(2) + " km/s",
  );
}

console.log("-- positions five years after the epoch");
for (const orbit of ORBITS) {
  const position = positionAt(orbit, 5);
  console.log(
    orbit.name.padEnd(8) + "x " + position.point.x.toFixed(4).padStart(8) + "  y " + position.point.y.toFixed(4).padStart(8) +
      "  r " + position.radius.toFixed(4).padStart(7) + "  longitude " + sexagesimal(bearing(position.point)) +
      "  (" + String(position.iterations) + " iterations)",
  );
}

console.log("-- consistency checks");
const earth = ORBITS[2];
const mars = ORBITS[3];
const start = positionAt(earth, 0);
const afterOneYear = positionAt(earth, period(earth));
const drift = length({ x: afterOneYear.point.x - start.point.x, y: afterOneYear.point.y - start.point.y });
console.log("Earth returns after one period: " + String(drift < 1e-9));
const samples = [0, 0.3, 0.9, 1.7, 2.4];
const radiusMatches = samples.every((t) => {
  const p = positionAt(mars, t);
  const difference = length(p.point) - p.radius;
  return (difference < 0 ? -difference : difference) < 1e-12;
});
console.log("radius equals the length of the position vector: " + String(radiusMatches));

// Kepler's second law: equal areas in equal times. The area swept in a short step
// is half the cross product of consecutive positions.
function sweptArea(orbit: Orbit, from: number, span: number, steps: number): number {
  let area = 0;
  let previous = positionAt(orbit, from).point;
  for (let i = 1; i <= steps; i++) {
    const next = positionAt(orbit, from + (span * i) / steps).point;
    area += (previous.x * next.y - previous.y * next.x) / 2;
    previous = next;
  }
  return area;
}
const halley = ORBITS[5];
const nearSun = sweptArea(halley, 0, 2, 4000);
const farOut = sweptArea(halley, 30, 2, 4000);
console.log("Halley sweeps " + nearSun.toFixed(4) + " au2 in two years near the Sun and " + farOut.toFixed(4) + " far out");

// Opposition of Mars: the smallest Earth-Mars distance in the next three years.
let closest = 1e9;
let closestAt = 0;
for (let day = 0; day <= 1095; day++) {
  const t = day / 365.25;
  const e = positionAt(earth, t).point;
  const m = positionAt(mars, t).point;
  const separation = length({ x: m.x - e.x, y: m.y - e.y });
  if (separation < closest) {
    closest = separation;
    closestAt = day;
  }
}
console.log("Mars is closest on day " + String(closestAt) + " at " + closest.toFixed(4) + " au");

console.log("-- angles");
for (const angle of [0, 45.5, 123.456789, 359.99999, -30, 725.25]) {
  console.log(String(angle).padStart(10) + " deg = " + sexagesimal(radians(angle)));
}
for (const bad of [1, 1.5, -0.1]) {
  try {
    solveKepler(1, bad, 1e-12);
  } catch (error) {
    console.log("refused: " + (error instanceof RangeError ? error.message : "?"));
  }
}
