import { Ascii } from "./ascii.ts";
import { Angle, clamp } from "./angle.ts";

const text = Ascii;

// The mean radius of the Earth in kilometres, and the length of a nautical mile.
export const EARTH_RADIUS = 6371;
export const KM_PER_NAUTICAL_MILE = 1.852;

export class CoordinateError extends Error {
  readonly input: string;

  constructor(input: string, reason: string) {
    super(`'${input}': ${reason}`);
    this.name = "CoordinateError";
    this.input = input;
  }
}

function isDigit(ch: string): boolean {
  const code = ch.codePointAt(0) ?? 0;
  return code < 128 && text.isAsciiDigit(code);
}

// Digits, with at most one decimal point between two of them where `point` allows one.
function isNumber(value: string, point: boolean): boolean {
  const chars = [...value];
  let points = 0;
  for (let i = 0; i < chars.length; i++) {
    if (chars[i] === ".") {
      if (!point || i === 0 || i === chars.length - 1) {
        return false;
      }
      points++;
    } else if (!isDigit(chars[i])) {
      return false;
    }
  }
  return chars.length > 0 && points <= 1;
}

// Reads one half of a position, such as 51d28.6'N: degrees, d, minutes, an apostrophe and a letter.
function parsePart(part: string, limit: number, positive: string, negative: string): Angle {
  const d = part.indexOf("d");
  const tick = part.indexOf("'");
  if (d < 1 || tick < d + 2 || tick !== part.length - 2) {
    throw new CoordinateError(part, "expected degrees, d, minutes, an apostrophe and a letter");
  }
  const degrees = part.slice(0, d);
  const minutes = part.slice(d + 1, tick);
  const letter = part.slice(tick + 1);
  if (!isNumber(degrees, false) || !isNumber(minutes, true)) {
    throw new CoordinateError(part, "degrees are whole digits and minutes are digits with at most one point");
  }
  if (letter !== positive && letter !== negative) {
    throw new CoordinateError(part, `the letter is ${positive} or ${negative}`);
  }
  const angle = Angle.ofMinutes(letter === positive ? 1 : -1, Number(degrees), Number(minutes));
  if (Number(minutes) >= 60 || angle.degrees > limit || angle.degrees < -limit) {
    throw new CoordinateError(part, `out of range: at most ${limit} degrees, and minutes below 60`);
  }
  return angle;
}

export class Coordinate {
  readonly latitude: Angle;
  readonly longitude: Angle;

  constructor(latitude: Angle, longitude: Angle) {
    if (!(latitude.degrees >= -90 && latitude.degrees <= 90)) {
      throw new CoordinateError(String(latitude.degrees), "a latitude lies between -90 and 90 degrees");
    }
    this.latitude = latitude;
    this.longitude = longitude.asLongitude();
  }

  static ofDegrees(latitude: number, longitude: number): Coordinate {
    return new Coordinate(Angle.ofDegrees(latitude), Angle.ofDegrees(longitude));
  }

  static parse(input: string): Coordinate {
    const parts = input.split(" ");
    if (parts.length !== 2) {
      throw new CoordinateError(input, "expected a latitude, a space and a longitude");
    }
    return new Coordinate(parsePart(parts[0], 90, "N", "S"), parsePart(parts[1], 180, "E", "W"));
  }

  toString(): string {
    return `${this.latitude.degreesMinutes(2, "N", "S")} ${this.longitude.degreesMinutes(3, "E", "W")}`;
  }
}

// The angle two places subtend at the centre of the sphere, by the haversine formula.
export function separation(a: Coordinate, b: Coordinate): Angle {
  const halfLatitude = Math.sin(b.latitude.minus(a.latitude).radians / 2);
  const halfLongitude = Math.sin(b.longitude.minus(a.longitude).radians / 2);
  const h = halfLatitude * halfLatitude + a.latitude.cos() * b.latitude.cos() * halfLongitude * halfLongitude;
  const haversine = h > 1 ? 1 : h;
  return Angle.ofRadians(2 * Math.atan2(Math.sqrt(haversine), Math.sqrt(1 - haversine)));
}

// The same angle by the spherical law of cosines: a second opinion for the haversine.
export function separationByCosines(a: Coordinate, b: Coordinate): Angle {
  const between = b.longitude.minus(a.longitude);
  const cosine = a.latitude.sin() * b.latitude.sin() + a.latitude.cos() * b.latitude.cos() * between.cos();
  return Angle.ofRadians(Math.acos(clamp(cosine)));
}

export function kilometres(arc: Angle): number {
  return arc.radians * EARTH_RADIUS;
}

// The bearing to leave `a` on to reach `b` along the great circle.
export function initialBearing(a: Coordinate, b: Coordinate): Angle {
  const between = b.longitude.minus(a.longitude);
  const y = between.sin() * b.latitude.cos();
  const x = a.latitude.cos() * b.latitude.sin() - a.latitude.sin() * b.latitude.cos() * between.cos();
  return Angle.ofRadians(Math.atan2(y, x)).asBearing();
}

// The bearing on arrival at `b`: the way back, turned around.
export function finalBearing(a: Coordinate, b: Coordinate): Angle {
  return initialBearing(b, a).plus(Angle.ofDegrees(180)).asBearing();
}

// Where a traveller is after leaving `start` on `bearing` and covering `arc` of a great circle.
export function destination(start: Coordinate, bearing: Angle, arc: Angle): Coordinate {
  const sinLatitude = start.latitude.sin() * arc.cos() + start.latitude.cos() * arc.sin() * bearing.cos();
  const latitude = Math.asin(clamp(sinLatitude));
  const y = bearing.sin() * arc.sin() * start.latitude.cos();
  const x = arc.cos() - start.latitude.sin() * sinLatitude;
  return new Coordinate(Angle.ofRadians(latitude), start.longitude.plus(Angle.ofRadians(Math.atan2(y, x))));
}

export function midpoint(a: Coordinate, b: Coordinate): Coordinate {
  const between = b.longitude.minus(a.longitude);
  const bx = b.latitude.cos() * between.cos();
  const by = b.latitude.cos() * between.sin();
  const east = a.latitude.cos() + bx;
  const latitude = Math.atan2(a.latitude.sin() + b.latitude.sin(), Math.sqrt(east * east + by * by));
  return new Coordinate(Angle.ofRadians(latitude), a.longitude.plus(Angle.ofRadians(Math.atan2(by, east))));
}

export interface TrackOffset {
  // Kilometres off the track: positive to the right of it, negative to the left.
  readonly across: number;
  // Kilometres from the start to the point of the track nearest the place.
  readonly along: number;
}

// How far `place` lies from the great circle that runs from `start` through `end`.
export function trackOffset(start: Coordinate, end: Coordinate, place: Coordinate): TrackOffset {
  const toPlace = separation(start, place);
  const turn = initialBearing(start, place).minus(initialBearing(start, end));
  const across = Math.asin(clamp(toPlace.sin() * turn.sin()));
  const along = Math.acos(clamp(toPlace.cos() / Math.cos(across)));
  return { across: across * EARTH_RADIUS, along: along * EARTH_RADIUS };
}
