import { Angle, fixed, PI } from "./angle.ts";
import { Coordinate, CoordinateError, EARTH_RADIUS, KM_PER_NAUTICAL_MILE } from "./sphere.ts";
import { destination, finalBearing, initialBearing, kilometres, midpoint } from "./sphere.ts";
import { separation, separationByCosines, trackOffset } from "./sphere.ts";
import { azimuth, daylight, elevation, noonElevation, solarTime } from "./sun.ts";
import type { Daylight } from "./sun.ts";

interface Place {
  readonly name: string;
  readonly at: Coordinate;
}

function place(name: string, latitude: number, longitude: number): Place {
  return { name, at: Coordinate.ofDegrees(latitude, longitude) };
}

function distance(a: Coordinate, b: Coordinate): number {
  return kilometres(separation(a, b));
}

function bearing(angle: Angle): string {
  return `${angle.bearingText()} ${angle.compassPoint()}`;
}

const london = place("London", 51.47, -0.4543);
const newYork = place("New York", 40.6413, -73.7781);
const tokyo = place("Tokyo", 35.5494, 139.7798);
const sydney = place("Sydney", -33.9399, 151.1753);
const singapore = place("Singapore", 1.3644, 103.9915);
const nairobi = place("Nairobi", -1.3192, 36.9278);
const reykjavik = place("Reykjavik", 63.985, -22.6056);

console.log(`-- arcs of known length on a sphere of radius ${EARTH_RADIUS} km`);
const origin = Coordinate.ofDegrees(0, 0);
const northPole = Coordinate.ofDegrees(90, 0);
const quarter = distance(origin, Coordinate.ofDegrees(0, 90));
console.log(`a quarter of the equator: ${fixed(quarter, 3)} km; pi R / 2 = ${fixed((PI * EARTH_RADIUS) / 2, 3)}`);
const poles = distance(northPole, Coordinate.ofDegrees(-90, 0));
console.log(`pole to pole: ${fixed(poles, 3)} km; pi R = ${fixed(PI * EARTH_RADIUS, 3)}`);
const antipodes = distance(Coordinate.ofDegrees(10, 20), Coordinate.ofDegrees(-10, -160));
console.log(`10N 20E to its antipode 10S 160W: ${fixed(antipodes, 3)} km`);
const minute = distance(origin, Coordinate.ofDegrees(1 / 60, 0));
console.log(`one minute of latitude: ${fixed(minute, 4)} km; a nautical mile is ${KM_PER_NAUTICAL_MILE} km`);
const samePole = distance(northPole, Coordinate.ofDegrees(90, 135));
console.log(`the pole named by two longitudes: ${fixed(samePole, 3)} km apart`);

console.log("-- routes");
console.log("from       to              km     nmi  leave      arrive     back");
const routes: [Place, Place][] = [
  [london, newYork],
  [london, tokyo],
  [sydney, singapore],
  [nairobi, singapore],
  [reykjavik, tokyo],
  [newYork, sydney],
];
let sameBothWays = true;
let cosinesAgree = true;
for (const [from, to] of routes) {
  const km = distance(from.at, to.at);
  sameBothWays = sameBothWays && Math.abs(km - distance(to.at, from.at)) < 1e-9;
  cosinesAgree = cosinesAgree && Math.abs(km - kilometres(separationByCosines(from.at, to.at))) < 0.001;
  const lengths = fixed(km, 1).padStart(8) + fixed(km / KM_PER_NAUTICAL_MILE, 1).padStart(8);
  const bearings = [initialBearing(from.at, to.at), finalBearing(from.at, to.at), initialBearing(to.at, from.at)];
  const columns = bearings.map((angle) => bearing(angle).padEnd(11)).join("");
  console.log(`${from.name.padEnd(11)}${to.name.padEnd(10)}${lengths}  ${columns}`.trimEnd());
}
console.log(`the same length both ways: ${sameBothWays}; the law of cosines agrees within a metre: ${cosinesAgree}`);

console.log("-- a route symmetric about the Greenwich meridian: 40N 30W to 40N 30E");
const west = Coordinate.ofDegrees(40, -30);
const east = Coordinate.ofDegrees(40, 30);
const leave = initialBearing(west, east);
const arrive = finalBearing(west, east);
const turned = fixed(leave.degrees + arrive.degrees, 6);
console.log(`leave on ${bearing(leave)}, arrive on ${bearing(arrive)}; the two bearings sum to ${turned}`);
const top = midpoint(west, east);
const vertex = Angle.ofRadians(Math.atan2(Math.sin(west.latitude.radians), west.latitude.cos() * Math.cos(PI / 6)));
const topLatitude = fixed(top.latitude.degrees, 4);
console.log(`midpoint ${top}, at latitude ${topLatitude}; the circle's vertex is at ${fixed(vertex.degrees, 4)}`);
const alongParallel = (60 * PI * EARTH_RADIUS * west.latitude.cos()) / 180;
console.log(`great circle ${fixed(distance(west, east), 1)} km; along the parallel ${fixed(alongParallel, 1)} km`);

console.log("-- sailing the great circle from London to Tokyo");
const whole = separation(london.at, tokyo.at);
const heading = initialBearing(london.at, tokyo.at);
console.log(`${london.at} to ${tokyo.at}: ${fixed(kilometres(whole), 1)} km`);
for (const quarters of [1, 2, 3]) {
  const waypoint = destination(london.at, heading, whole.times(quarters / 4));
  const out = fixed(distance(london.at, waypoint), 1).padStart(6);
  const toGo = fixed(distance(waypoint, tokyo.at), 1).padStart(6);
  const onwards = bearing(initialBearing(waypoint, tokyo.at));
  console.log(`  ${quarters}/4  ${waypoint}  ${out} km out, ${toGo} km to go on ${onwards}`);
}
const landfall = destination(london.at, heading, whole);
const halfway = destination(london.at, heading, whole.times(0.5));
console.log(
  `landfall within a metre of Tokyo: ${distance(landfall, tokyo.at) < 0.001}; ` +
    `the midpoint formula agrees with 2/4: ${distance(halfway, midpoint(london.at, tokyo.at)) < 0.001}`,
);

console.log("-- off the track");
const offsets: [string, Coordinate, Coordinate, Coordinate][] = [
  ["equator eastwards, 30N 45E", origin, Coordinate.ofDegrees(0, 90), Coordinate.ofDegrees(30, 45)],
  ["equator eastwards, 20S 10E", origin, Coordinate.ofDegrees(0, 90), Coordinate.ofDegrees(-20, 10)],
  ["London to New York, Reykjavik", london.at, newYork.at, reykjavik.at],
  ["London to New York, its midpoint", london.at, newYork.at, midpoint(london.at, newYork.at)],
];
for (const [label, start, end, where] of offsets) {
  const offset = trackOffset(start, end, where);
  const side = Math.abs(offset.across) < 0.001 ? "on it" : offset.across < 0 ? "to the left" : "to the right";
  console.log(`${label}: ${fixed(Math.abs(offset.across), 3)} km ${side}, ${fixed(offset.along, 3)} km along`);
}

console.log("-- positions as text");
const places = [london, newYork, tokyo, sydney, singapore, nairobi, reykjavik];
const unchanged = places.every((p) => Coordinate.parse(p.at.toString()).toString() === p.at.toString());
console.log(`written and read back unchanged: ${unchanged}`);
const read = Coordinate.parse("33d56.4'S 151d10.5'E");
console.log(`33d56.4'S 151d10.5'E is ${fixed(read.latitude.degrees, 4)} ${fixed(read.longitude.degrees, 4)}`);
const inputs = [
  "91d00.0'N 000d00.0'E",
  "51d28.6'N 000d27.7'X",
  "51d2x.6'N 000d27.7'W",
  "51d60.0'N 000d27.7'W",
  "51d28.6'N",
  "51.28d6'N 000d27.7'W",
];
for (const input of inputs) {
  try {
    console.log(`${input} is ${Coordinate.parse(input)}`);
  } catch (error) {
    if (!(error instanceof CoordinateError)) {
      throw error;
    }
    console.log(`${error.name}: ${error.message}`);
  }
}

function daylightText(day: Daylight): string {
  switch (day.kind) {
    case "day":
      return `${fixed(day.hours, 2).padStart(5)} h`;
    case "midnight sun":
      return "all day";
    case "polar night":
      return " no day";
    default: {
      const unreachable: never = day;
      return unreachable;
    }
  }
}

console.log("-- the sun at noon, and the length of the day");
const declinations = [-23.44, 0, 23.44].map((degrees) => Angle.ofDegrees(degrees));
console.log("latitude   December solstice   equinox             June solstice");
const noonChecks: boolean[] = [];
for (const degrees of [0, 23.44, 51.47, 60, 70, -33.94]) {
  const latitude = Angle.ofDegrees(degrees);
  const cells = declinations.map((declination) => {
    const noon = noonElevation(latitude, declination);
    const general = elevation(latitude, declination, Angle.ofDegrees(0));
    noonChecks.push(Math.abs(noon.degrees - general.degrees) < 1e-6);
    return `${fixed(noon.degrees, 2).padStart(6)}  ${daylightText(daylight(latitude, declination))}`.padEnd(20);
  });
  console.log(`${fixed(degrees, 2).padStart(7)}   ${cells.join("")}`.trimEnd());
}
console.log(`the noon rule agrees with the general formula: ${noonChecks.every(agrees => agrees)}`);

console.log("-- London on the June solstice");
const june = Angle.ofDegrees(23.44);
const londonLatitude = london.at.latitude;
for (const hours of [-12, -8, -4, 0, 4, 8]) {
  const hourAngle = Angle.ofDegrees(hours * 15);
  const height = elevation(londonLatitude, june, hourAngle);
  const direction = bearing(azimuth(londonLatitude, june, hourAngle));
  console.log(`${solarTime(hourAngle)}  ${fixed(height.degrees, 2).padStart(6)}  ${direction}`);
}
const longest = daylight(londonLatitude, june);
if (longest.kind === "day") {
  const sunset = Angle.ofDegrees(360 - longest.sunriseAzimuth.degrees);
  const sunrise = bearing(longest.sunriseAzimuth);
  console.log(`sunrise on ${sunrise}, sunset on ${bearing(sunset)}, ${fixed(longest.hours, 2)} hours apart`);
}
